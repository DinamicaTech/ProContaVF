using System.Globalization;
using System.Text;
using ProConta.Contabilidad.Asientos;
using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Contexto;
using ProConta.Nucleo.Resultados;

namespace ProConta.Contabilidad.Plantillas;

/// <summary>
/// Catálogo de plantillas de serie (las que vienen con el programa), leído del mismo fichero que siembra la migración
/// (src/ProConta.Datos.Esquema/Semillas/PlantillasAsientoCatalogo.json, incrustado también aquí). Cada una lleva su clave de serie.
/// </summary>
public static class CatalogoSerie
{
    private static readonly Lazy<IReadOnlyList<PlantillaAsiento>> _plantillas = new(() =>
    {
        using var flujo = typeof(CatalogoSerie).Assembly.GetManifestResourceStream("ProConta.Contabilidad.Plantillas.PlantillasAsientoCatalogo.json")
            ?? throw new InvalidOperationException("Falta el catálogo incrustado PlantillasAsientoCatalogo.json en ProConta.Contabilidad.");
        using var lector = new StreamReader(flujo, Encoding.UTF8);
        return PlantillasJson.LeerCatalogo(lector.ReadToEnd());
    });

    public static IReadOnlyList<PlantillaAsiento> Plantillas => _plantillas.Value;

    /// <summary>La versión de serie de la plantilla con esa clave, o null si el programa ya no la trae.</summary>
    public static PlantillaAsiento? DeClave(string? clave) =>
        string.IsNullOrWhiteSpace(clave) ? null : Plantillas.FirstOrDefault(p => string.Equals(p.ClaveSerie, clave, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// La plantilla de serie difiere de su versión de serie en algo que se edita en el mantenimiento: nombre, descripción, clase, origen, regla de
    /// fecha, agrupar, motivo, orden, datos, líneas o ejemplo. Activarla o desactivarla no cuenta como cambio. Una plantilla propia nunca está cambiada.
    /// </summary>
    public static bool EstaCambiada(PlantillaAsiento p) => DeClave(p.ClaveSerie) is { } serie && Huella(p) != Huella(serie);

    /// <summary>Las dos versiones tienen lo mismo en todo lo que se edita en el mantenimiento, incluido si está activa.</summary>
    public static bool MismoContenido(PlantillaAsiento a, PlantillaAsiento b) => a.Activa == b.Activa && Huella(a) == Huella(b);

    /// <summary>Todo lo que se edita de una plantilla en un texto, para comparar dos versiones.</summary>
    internal static string Huella(PlantillaAsiento p)
    {
        static string T(string? s) => (s ?? "").Trim();
        var sb = new StringBuilder();
        sb.Append(T(p.Nombre)).Append('|').Append(T(p.Descripcion).Replace("\r\n", "\n")).Append('|').Append(p.Clase).Append('|').Append(p.Origen).Append('|')
            .Append(T(p.ClaveProceso)).Append('|').Append(p.ReglaFecha).Append('|').Append(p.AgruparPorCuenta).Append('|').Append(T(p.MotivoPropuesto)).Append('|')
            .Append(p.Orden).Append('|').Append(p.IdSociedad ?? "").Append('\n');
        foreach (var d in p.Datos.OrderBy(d => d.Orden))
            sb.Append("D|").Append(T(d.Nombre)).Append('|').Append(T(d.Etiqueta)).Append('|').Append(d.Tipo).Append('|').Append(T(d.ValorPropuesto)).Append('|')
                .Append(T(d.FiltroCuenta)).Append('|').Append(T(d.Ayuda)).Append('|').Append(d.Obligatorio).Append('\n');
        foreach (var l in p.Lineas.OrderBy(l => l.NumeroAsiento).ThenBy(l => l.Orden))
            sb.Append("L|").Append(l.NumeroAsiento).Append('|').Append(l.Orden).Append('|').Append(T(l.Cuenta)).Append('|').Append(T(l.Lado)).Append('|').Append(T(l.Importe)).Append('|')
                .Append(T(l.Concepto)).Append('|').Append(T(l.Centro)).Append('|').Append(T(l.Condicion)).Append('|').Append(l.PorCadaApunte).Append('\n');
        sb.Append(EjemploEditable.Leer(p.Ejemplo).Json(p.Origen, p.Datos.Select(d => d.Nombre)));
        return sb.ToString();
    }
}

/// <summary>Una plantilla en la lista del mantenimiento: cuántos asientos se han hecho con ella y si es de serie y está cambiada.</summary>
public sealed record ResumenPlantilla(PlantillaAsiento Plantilla, int Usos, bool Cambiada);

/// <summary>Un asiento del ejercicio de trabajo para «Copiar de un asiento real…».</summary>
public sealed record AsientoParaEjemplo(int IdAsiento, DateTime Fecha, string Descripcion, int Apuntes);

/// <summary>Lo que la pantalla de mantenimiento pide a las plantillas guardadas (en el programa, <see cref="ServicioMantenimientoPlantillas"/>).</summary>
public interface IAlmacenPlantillas
{
    Task<bool> PuedeEditarAsync();

    /// <summary>El operador puede cambiar las plantillas de sistema: solo un administrador (contabilidad/plantillas-asiento/mantenimiento 2026-12-04 19:31).</summary>
    Task<bool> PuedeEditarSistemaAsync() => Task.FromResult(false);
    Task<IReadOnlyList<ResumenPlantilla>> ListarAsync(string idSociedad);
    Task<Resultado<PlantillaAsiento>> GuardarAsync(PlantillaAsiento p);
    Task<Resultado<int>> ActivarAsync(IReadOnlyList<int> ids, bool activa);
    Task<Resultado<int>> EliminarAsync(IReadOnlyList<int> ids);
    Task<Resultado<PlantillaAsiento>> VolverASerieAsync(int idPlantilla);
    Task<IReadOnlyList<AsientoParaEjemplo>> AsientosParaEjemploAsync(ContextoSociedadEjercicio contexto, string? texto);
    Task<Resultado<PlantillaAsiento>> CopiarAsientoEnEjemploAsync(PlantillaAsiento p, int idAsiento);
}

/// <summary>
/// Mantenimiento de plantillas de asiento (contabilidad/plantillas-asiento/mantenimiento 2026-12-02 08:44): listar con sus usos, guardar con
/// todas las comprobaciones, activar y desactivar, eliminar solo si ningún asiento la usa, volver a la versión de serie, y las operaciones sin BD
/// de crear, duplicar y renombrar un dato. Escribir exige el permiso de Parámetros y tablas (MANTENIMIENTO.EDITAR), que comprueba
/// <paramref name="puedeEditar"/>. Las plantillas de sistema solo las cambia un administrador (<paramref name="esAdministrador"/>; sin él, nadie),
/// y nunca su tipo, su clase, su origen, su proceso ni su empresa, que las ligan al proceso que las ejecuta; tampoco se desactivan ni se eliminan.
/// </summary>
public sealed class ServicioMantenimientoPlantillas(IBaseDatos bd, Func<Task<bool>> puedeEditar, IMotorAsientos? motor = null, Func<Task<bool>>? esAdministrador = null)
    : IAlmacenPlantillas
{
    /// <summary>El operador puede cambiar las plantillas (MANTENIMIENTO.EDITAR).</summary>
    public Task<bool> PuedeEditarAsync() => puedeEditar();

    /// <summary>El operador puede cambiar las plantillas de sistema: tiene MANTENIMIENTO.EDITAR y es administrador.</summary>
    public async Task<bool> PuedeEditarSistemaAsync() => esAdministrador is not null && await puedeEditar() && await esAdministrador();

    private readonly IMotorAsientos _motor = motor ?? new MotorAsientosAccess(bd);

    /// <summary>Plantillas comunes y de la empresa (también las desactivadas y las de sistema), con los asientos hechos con cada una.</summary>
    public Task<IReadOnlyList<ResumenPlantilla>> ListarAsync(string idSociedad) => bd.EjecutarAsync<IReadOnlyList<ResumenPlantilla>>(async s =>
    {
        var usos = (await s.ConsultarAsync("SELECT IdPlantillaAsiento, COUNT(*) AS Usos FROM Asientos WHERE IdPlantillaAsiento IS NOT NULL GROUP BY IdPlantillaAsiento",
            f => (Id: f.Entero("IdPlantillaAsiento"), Usos: f.Entero("Usos")))).ToDictionary(x => x.Id, x => x.Usos);
        var ids = await s.ConsultarAsync("SELECT IdPlantillaAsiento FROM PlantillasAsiento WHERE IdSociedad IS NULL OR IdSociedad = ? ORDER BY Orden, Nombre",
            f => f.Entero("IdPlantillaAsiento"), idSociedad);
        var lista = new List<ResumenPlantilla>();
        foreach (var id in ids)
            if (await ServicioPlantillasAsiento.CargarAsync(s, id) is { } p)
                lista.Add(new ResumenPlantilla(p, usos.GetValueOrDefault(id), CatalogoSerie.EstaCambiada(p) || p.ProtegidaDeCargas));
        return lista;
    });

    public Task<PlantillaAsiento?> ObtenerAsync(int idPlantilla) => bd.EjecutarAsync(s => ServicioPlantillasAsiento.CargarAsync(s, idPlantilla));

    /// <summary>Asientos hechos con la plantilla (Asientos.IdPlantillaAsiento), en cualquier empresa y ejercicio.</summary>
    public Task<int> UsosAsync(int idPlantilla) => bd.EjecutarAsync(async s =>
        Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM Asientos WHERE IdPlantillaAsiento = ?", idPlantilla), CultureInfo.InvariantCulture));

    // ---------- sin BD ----------

    /// <summary>Plantilla nueva en blanco: una línea al Debe y otra al Haber vacías y el ejemplo que necesita su origen. Sin guardar.</summary>
    public static PlantillaAsiento Nueva(string nombre, ClasePlantilla clase, OrigenPlantilla origen, int orden, string? idSociedad = null)
    {
        origen = clase == ClasePlantilla.Guia ? OrigenPlantilla.Ninguno : origen;
        var ejemplo = EjemploEditable.Leer(null);
        ejemplo.PrepararPara(origen);
        return new PlantillaAsiento(0, nombre.Trim(), "", TipoPlantilla.Usuario, origen, [],
            [new LineaPlantilla(1, 1, "", "D", "", "\"\""), new LineaPlantilla(1, 2, "", "H", "", "\"\"")],
            idSociedad, null, ReglaFecha.TrimestreActivo, false, true, null, ejemplo.Json(origen, []), orden, clase);
    }

    /// <summary>
    /// Copia de otra plantilla con otro nombre, clase y origen: se lleva la descripción, los datos, las líneas y el ejemplo; no la clave de serie.
    /// Al pasar a guía, los lados relativos al origen se fijan (Mismo → Debe, Contrario → Haber) y se quita «por cada apunte». Sin guardar.
    /// </summary>
    public static PlantillaAsiento Duplicar(PlantillaAsiento base_, string nombre, ClasePlantilla clase, OrigenPlantilla origen, int orden)
    {
        origen = clase == ClasePlantilla.Guia ? OrigenPlantilla.Ninguno : origen;
        var lineas = base_.Lineas.Select(l => origen == OrigenPlantilla.Ninguno
            ? l with { Lado = l.Lado.Trim().ToUpperInvariant() switch { "MISMO" => "D", "CONTRARIO" => "H", _ => l.Lado }, PorCadaApunte = false }
            : origen is not (OrigenPlantilla.Asiento or OrigenPlantilla.Apunte) ? l with { PorCadaApunte = false } : l).ToList();
        var ejemplo = EjemploEditable.Leer(base_.Ejemplo);
        ejemplo.PrepararPara(origen);
        return base_ with
        {
            IdPlantilla = 0, Nombre = nombre.Trim(), Tipo = TipoPlantilla.Usuario, Clase = clase, Origen = origen, ClaveProceso = null, ClaveSerie = null,
            Activa = true, Orden = orden, Lineas = lineas, Ejemplo = ejemplo.Json(origen, base_.Datos.Select(d => d.Nombre)),
            ReglaFecha = origen is OrigenPlantilla.Asiento or OrigenPlantilla.Apunte ? base_.ReglaFecha : ReglaFecha.TrimestreActivo,
        };
    }

    /// <summary>
    /// Renombra un dato de entrada: su nombre, todas las fórmulas de la plantilla que lo usan (líneas y valores propuestos) y su valor en el
    /// ejemplo. Devuelve la plantilla y cuántas veces lo ha cambiado en las fórmulas.
    /// </summary>
    public static (PlantillaAsiento Plantilla, int Cambios) RenombrarDato(PlantillaAsiento p, string viejo, string nuevo)
    {
        if (string.IsNullOrWhiteSpace(viejo) || string.IsNullOrWhiteSpace(nuevo) || !ComprobadorPlantillas.NombreValido.IsMatch(nuevo.Trim())) return (p, 0);
        nuevo = nuevo.Trim();
        var cambios = 0;
        string? R(string? f)
        {
            if (f is null) return null;
            var (texto, n) = Formula.Renombrar(f, viejo, nuevo);
            cambios += n;
            return texto;
        }
        var datos = p.Datos.Select(d => d with
        {
            Nombre = string.Equals(d.Nombre, viejo, StringComparison.OrdinalIgnoreCase) ? nuevo : d.Nombre,
            ValorPropuesto = R(d.ValorPropuesto),
        }).ToList();
        var lineas = p.Lineas.Select(l => l with
        {
            Cuenta = R(l.Cuenta)!, Lado = ComprobadorPlantillas.LadosFijos.Contains(l.Lado.Trim().ToUpperInvariant()) ? l.Lado : R(l.Lado)!, Importe = R(l.Importe)!,
            Concepto = R(l.Concepto), Centro = R(l.Centro), Condicion = R(l.Condicion),
        }).ToList();
        var ejemplo = EjemploEditable.Leer(p.Ejemplo);
        ejemplo.RenombrarDato(viejo, nuevo);
        return (p with { Datos = datos, Lineas = lineas, Ejemplo = ejemplo.Json(p.Origen, datos.Select(d => d.Nombre)) }, cambios);
    }

    // ---------- escritura ----------

    /// <summary>
    /// Guarda la plantilla (nueva si su id es 0) después de comprobarla: con cualquier error no graba nada y devuelve todos los errores, cada uno
    /// con lo que hay que cambiar. Las de sistema no se guardan. Conserva la clave de serie y la empresa de la guardada. Devuelve la guardada.
    /// </summary>
    public async Task<Resultado<PlantillaAsiento>> GuardarAsync(PlantillaAsiento p)
    {
        if (await SinPermisoAsync() is { } permiso) return Resultado<PlantillaAsiento>.Fallo(permiso);
        var guardada = p.IdPlantilla > 0 ? await ObtenerAsync(p.IdPlantilla) : null;
        if (p.IdPlantilla > 0 && guardada is null)
            return Resultado<PlantillaAsiento>.Fallo(new Error("Plantillas.NoEncontrada", $"La plantilla «{p.Nombre}» ya no existe.", p.ToString(),
                "Otra persona la ha eliminado mientras la editabas.", "Vuelve a cargar la lista y créala de nuevo con «Nueva plantilla…» si la necesitas."));
        if (guardada?.Tipo == TipoPlantilla.Sistema) return await GuardarSistemaAsync(p, guardada);
        if (p.Tipo == TipoPlantilla.Sistema)
            return Resultado<PlantillaAsiento>.Fallo(new Error("Plantillas.SistemaNueva", "Las plantillas de sistema no se crean aquí.", p.ToString(),
                "Las crea el programa para cada proceso (la nómina, los movimientos bancarios…).", "Crea una guía o una corrección con «Nueva plantilla…»."));

        p = p with
        {
            Nombre = p.Nombre.Trim(), Tipo = TipoPlantilla.Usuario, ClaveSerie = guardada?.ClaveSerie, ClaveProceso = null,
            Origen = p.Clase == ClasePlantilla.Guia ? OrigenPlantilla.Ninguno : p.Origen,
            Datos = p.Datos.Select((d, i) => d with { Nombre = d.Nombre.Trim(), Etiqueta = string.IsNullOrWhiteSpace(d.Etiqueta) ? d.Nombre.Trim() : d.Etiqueta.Trim(), Orden = i + 1 }).ToList(),
            Lineas = Renumerar(p.Lineas),
        };
        var comprobacion = ComprobadorPlantillas.Comprobar(p);
        var errores = comprobacion.Errores.Select(e => new Error("Plantillas.NoValida", e.ToString(), p.ToString(), null,
            $"Corrígelo en la pestaña {(e.Pestana == PestanaPlantilla.Lineas ? "Líneas" : e.Pestana.ToString())} de la plantilla y vuelve a guardar.")).ToList();
        var repetida = await bd.EjecutarAsync(s => s.EscalarAsync(
            "SELECT TOP 1 IdPlantillaAsiento FROM PlantillasAsiento WHERE Nombre = ? AND IdPlantillaAsiento <> ? AND (IdSociedad IS NULL OR ? IS NULL OR IdSociedad = ?)",
            p.Nombre, p.IdPlantilla, p.IdSociedad, p.IdSociedad));
        if (repetida is not null and not DBNull)
            errores.Insert(0, new Error("Plantillas.NombreRepetido", $"Ya hay otra plantilla «{p.Nombre}».", p.ToString(),
                "Dos plantillas con el mismo nombre no se distinguirían en las listas.", "Ponle otro nombre en la pestaña General."));
        if (errores.Count > 0) return Resultado<PlantillaAsiento>.Fallo(errores);

        var id = await bd.EnTransaccionAsync(async s =>
        {
            object Nulo(string? t) => string.IsNullOrWhiteSpace(t) ? DBNull.Value : t.Trim();
            int id;
            if (p.IdPlantilla > 0)
            {
                id = p.IdPlantilla;
                await s.EjecutarAsync(
                    "UPDATE PlantillasAsiento SET Nombre = ?, Descripcion = ?, Tipo = ?, Clase = ?, IdSociedad = ?, Origen = ?, ClaveProceso = ?, ReglaFecha = ?, AgruparPorCuenta = ?, " +
                    "Activa = ?, MotivoPropuesto = ?, Ejemplo = ?, Orden = ? WHERE IdPlantillaAsiento = ?",
                    p.Nombre, Nulo(p.Descripcion), "USUARIO", PlantillasJson.Codigo(p.Clase), Nulo(p.IdSociedad), PlantillasJson.Codigo(p.Origen), DBNull.Value,
                    PlantillasJson.Codigo(p.ReglaFecha), p.AgruparPorCuenta, p.Activa, Nulo(p.MotivoPropuesto), Nulo(p.Ejemplo), (short)p.Orden, id);
                await s.EjecutarAsync("DELETE FROM PlantillasAsientoDatos WHERE IdPlantillaAsiento = ?", id);
                await s.EjecutarAsync("DELETE FROM PlantillasAsientoLineas WHERE IdPlantillaAsiento = ?", id);
            }
            else
            {
                await s.EjecutarAsync(
                    "INSERT INTO PlantillasAsiento (Nombre, Descripcion, Tipo, Clase, IdSociedad, Origen, ClaveProceso, ReglaFecha, AgruparPorCuenta, Activa, MotivoPropuesto, Ejemplo, Orden) " +
                    "VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
                    p.Nombre, Nulo(p.Descripcion), "USUARIO", PlantillasJson.Codigo(p.Clase), Nulo(p.IdSociedad), PlantillasJson.Codigo(p.Origen), DBNull.Value,
                    PlantillasJson.Codigo(p.ReglaFecha), p.AgruparPorCuenta, p.Activa, Nulo(p.MotivoPropuesto), Nulo(p.Ejemplo), (short)p.Orden);
                id = Convert.ToInt32(await s.UltimoIdAsync(), CultureInfo.InvariantCulture);
            }
            await InsertarDatosYLineasAsync(s, id, p);
            return id;
        });
        return Resultado<PlantillaAsiento>.Correcto((await ObtenerAsync(id))!);
    }

    /// <summary>
    /// Guarda una plantilla de sistema cambiada por el administrador (contabilidad/plantillas-asiento/mantenimiento 2026-12-04 19:31): sus datos,
    /// líneas, fórmulas, descripción, ejemplo y demás; nunca su tipo, clase, origen, proceso, empresa ni si está activa, que se toman de la
    /// guardada. La comprueba igual que las demás y la marca como cambiada a mano, para que ninguna carga de su proceso ni del catálogo la pise.
    /// </summary>
    private async Task<Resultado<PlantillaAsiento>> GuardarSistemaAsync(PlantillaAsiento p, PlantillaAsiento guardada)
    {
        if (!await PuedeEditarSistemaAsync()) return Resultado<PlantillaAsiento>.Fallo(SoloAdministrador(guardada));
        p = p with
        {
            Nombre = p.Nombre.Trim(), Tipo = TipoPlantilla.Sistema, Clase = guardada.Clase, Origen = guardada.Origen, ClaveProceso = guardada.ClaveProceso,
            IdSociedad = guardada.IdSociedad, ClaveSerie = guardada.ClaveSerie, Activa = guardada.Activa, CambiadaAMano = true,
            Datos = p.Datos.Select((d, i) => d with { Nombre = d.Nombre.Trim(), Etiqueta = string.IsNullOrWhiteSpace(d.Etiqueta) ? d.Nombre.Trim() : d.Etiqueta.Trim(), Orden = i + 1 }).ToList(),
            Lineas = Renumerar(p.Lineas),
        };
        var comprobacion = ComprobadorPlantillas.Comprobar(p);
        var errores = comprobacion.Errores.Select(e => new Error("Plantillas.NoValida", e.ToString(), p.ToString(), null,
            $"Corrígelo en la pestaña {(e.Pestana == PestanaPlantilla.Lineas ? "Líneas" : e.Pestana.ToString())} de la plantilla y vuelve a guardar.")).ToList();
        if (!string.Equals(p.Nombre, guardada.Nombre, StringComparison.Ordinal))
        {
            var repetida = await bd.EjecutarAsync(s => s.EscalarAsync(
                "SELECT TOP 1 IdPlantillaAsiento FROM PlantillasAsiento WHERE Nombre = ? AND IdPlantillaAsiento <> ? AND (IdSociedad IS NULL OR ? IS NULL OR IdSociedad = ?)",
                p.Nombre, p.IdPlantilla, p.IdSociedad, p.IdSociedad));
            if (repetida is not null and not DBNull)
                errores.Insert(0, new Error("Plantillas.NombreRepetido", $"Ya hay otra plantilla «{p.Nombre}».", p.ToString(),
                    "Dos plantillas con el mismo nombre no se distinguirían en las listas.", "Ponle otro nombre en la pestaña General."));
        }
        if (errores.Count > 0) return Resultado<PlantillaAsiento>.Fallo(errores);
        await bd.EnTransaccionAsync(async s =>
        {
            object Nulo(string? t) => string.IsNullOrWhiteSpace(t) ? DBNull.Value : t.Trim();
            await s.EjecutarAsync(
                "UPDATE PlantillasAsiento SET Nombre = ?, Descripcion = ?, ReglaFecha = ?, AgruparPorCuenta = ?, MotivoPropuesto = ?, Ejemplo = ?, Orden = ?, CambiadaAMano = ? " +
                "WHERE IdPlantillaAsiento = ?",
                p.Nombre, Nulo(p.Descripcion), PlantillasJson.Codigo(p.ReglaFecha), p.AgruparPorCuenta, Nulo(p.MotivoPropuesto), Nulo(p.Ejemplo), (short)p.Orden, true,
                p.IdPlantilla);
            await s.EjecutarAsync("DELETE FROM PlantillasAsientoDatos WHERE IdPlantillaAsiento = ?", p.IdPlantilla);
            await s.EjecutarAsync("DELETE FROM PlantillasAsientoLineas WHERE IdPlantillaAsiento = ?", p.IdPlantilla);
            await InsertarDatosYLineasAsync(s, p.IdPlantilla, p);
            return 0;
        });
        return Resultado<PlantillaAsiento>.Correcto((await ObtenerAsync(p.IdPlantilla))!);
    }

    /// <summary>Activa o desactiva las plantillas (las de sistema no se tocan). Desactivada, deja de ofrecerse; los asientos conservan su enlace.</summary>
    public async Task<Resultado<int>> ActivarAsync(IReadOnlyList<int> ids, bool activa)
    {
        if (await SinPermisoAsync() is { } permiso) return Resultado<int>.Fallo(permiso);
        var cambiadas = 0;
        foreach (var id in ids)
        {
            if (await ObtenerAsync(id) is not { } p) continue;
            if (p.Tipo == TipoPlantilla.Sistema) return Resultado<int>.Fallo(Sistema(p));
            cambiadas += await bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE PlantillasAsiento SET Activa = ? WHERE IdPlantillaAsiento = ?", activa, id));
        }
        return Resultado<int>.Correcto(cambiadas);
    }

    /// <summary>
    /// Elimina las plantillas, solo si ningún asiento se hizo con ellas; si alguna se usó, no elimina ninguna y el error dice cuáles y que se
    /// desactiven. Las de sistema no se eliminan.
    /// </summary>
    public async Task<Resultado<int>> EliminarAsync(IReadOnlyList<int> ids)
    {
        if (await SinPermisoAsync() is { } permiso) return Resultado<int>.Fallo(permiso);
        var plantillas = new List<PlantillaAsiento>();
        var errores = new List<Error>();
        foreach (var id in ids)
        {
            if (await ObtenerAsync(id) is not { } p) continue;
            if (p.Tipo == TipoPlantilla.Sistema) { errores.Add(Sistema(p)); continue; }
            var usos = await UsosAsync(id);
            if (usos > 0)
                errores.Add(new Error("Plantillas.Usada", $"«{p.Nombre}» no se puede eliminar: se han hecho {usos} {(usos == 1 ? "asiento" : "asientos")} con ella.", p.ToString(),
                    "Los asientos conservan el enlace a la plantilla con la que se hicieron.", "Desactívala (clic derecho › Desactivar): deja de ofrecerse y los asientos no cambian."));
            plantillas.Add(p);
        }
        if (errores.Count > 0) return Resultado<int>.Fallo(errores);
        await bd.EnTransaccionAsync(async s =>
        {
            foreach (var p in plantillas)
            {
                await s.EjecutarAsync("DELETE FROM PlantillasAsientoDatos WHERE IdPlantillaAsiento = ?", p.IdPlantilla);
                await s.EjecutarAsync("DELETE FROM PlantillasAsientoLineas WHERE IdPlantillaAsiento = ?", p.IdPlantilla);
                await s.EjecutarAsync("DELETE FROM PlantillasAsiento WHERE IdPlantillaAsiento = ?", p.IdPlantilla);
            }
            return 0;
        });
        return Resultado<int>.Correcto(plantillas.Count);
    }

    /// <summary>
    /// Deja una plantilla de serie como viene con el programa (nombre, descripción, clase, origen, datos, líneas, ejemplo y orden), conservando
    /// si está activa. Se pierden los cambios del propietario. Devuelve la plantilla como queda.
    /// </summary>
    public async Task<Resultado<PlantillaAsiento>> VolverASerieAsync(int idPlantilla)
    {
        if (await SinPermisoAsync() is { } permiso) return Resultado<PlantillaAsiento>.Fallo(permiso);
        if (await ObtenerAsync(idPlantilla) is not { } p)
            return Resultado<PlantillaAsiento>.Fallo(new Error("Plantillas.NoEncontrada", "La plantilla ya no existe.", null, "Otra persona la ha eliminado.", "Vuelve a cargar la lista."));
        if (CatalogoSerie.DeClave(p.ClaveSerie) is not { } serie)
            return Resultado<PlantillaAsiento>.Fallo(new Error("Plantillas.NoEsDeSerie", $"«{p.Nombre}» no viene con el programa: no tiene versión de serie.", p.ToString(),
                "Solo las plantillas de serie (las que trae el programa) tienen una versión a la que volver.", "Si quieres deshacer tus cambios sin guardar, pulsa Cancelar."));
        if (p.Tipo == TipoPlantilla.Sistema && !await PuedeEditarSistemaAsync()) return Resultado<PlantillaAsiento>.Fallo(SoloAdministrador(p));
        var nombreOcupado = await bd.EjecutarAsync(s => s.EscalarAsync(
            "SELECT TOP 1 IdPlantillaAsiento FROM PlantillasAsiento WHERE Nombre = ? AND IdPlantillaAsiento <> ?", serie.Nombre, idPlantilla));
        if (nombreOcupado is not null and not DBNull)
            return Resultado<PlantillaAsiento>.Fallo(new Error("Plantillas.NombreRepetido", $"Otra plantilla se llama ya «{serie.Nombre}», el nombre de serie de esta.", p.ToString(),
                "Volver a la versión de serie le pondría ese nombre y habría dos iguales.", $"Cambia antes el nombre de la otra plantilla «{serie.Nombre}» y vuelve a intentarlo."));
        await bd.EnTransaccionAsync(async s =>
        {
            await s.EjecutarAsync(
                "UPDATE PlantillasAsiento SET Nombre = ?, Descripcion = ?, Tipo = ?, Clase = ?, Origen = ?, ClaveProceso = ?, ReglaFecha = ?, AgruparPorCuenta = ?, " +
                "MotivoPropuesto = ?, Ejemplo = ?, Orden = ?, CambiadaAMano = ? WHERE IdPlantillaAsiento = ?",
                serie.Nombre, serie.Descripcion, PlantillasJson.Codigo(serie.Tipo), PlantillasJson.Codigo(serie.Clase), PlantillasJson.Codigo(serie.Origen),
                (object?)serie.ClaveProceso ?? DBNull.Value, PlantillasJson.Codigo(serie.ReglaFecha), serie.AgruparPorCuenta, (object?)serie.MotivoPropuesto ?? DBNull.Value,
                (object?)serie.Ejemplo ?? DBNull.Value, (short)serie.Orden, false, idPlantilla);
            await s.EjecutarAsync("DELETE FROM PlantillasAsientoDatos WHERE IdPlantillaAsiento = ?", idPlantilla);
            await s.EjecutarAsync("DELETE FROM PlantillasAsientoLineas WHERE IdPlantillaAsiento = ?", idPlantilla);
            await InsertarDatosYLineasAsync(s, idPlantilla, serie);
            return 0;
        });
        return Resultado<PlantillaAsiento>.Correcto((await ObtenerAsync(idPlantilla))!);
    }

    // ---------- «Copiar de un asiento real…» ----------

    /// <summary>Asientos del ejercicio de trabajo para elegir el ejemplo, los más recientes primero; con texto, los que lo tienen en la descripción o en su número.</summary>
    public Task<IReadOnlyList<AsientoParaEjemplo>> AsientosParaEjemploAsync(ContextoSociedadEjercicio contexto, string? texto) => bd.EjecutarAsync<IReadOnlyList<AsientoParaEjemplo>>(async s =>
    {
        var filtro = (texto ?? "").Trim();
        var porNumero = int.TryParse(filtro.TrimStart('#'), NumberStyles.Integer, CultureInfo.InvariantCulture, out var numero);
        var sql = "SELECT TOP 100 a.IdAsiento, a.FechaContable, a.Descripcion, (SELECT COUNT(*) FROM Apuntes AS ap WHERE ap.IdAsiento = a.IdAsiento) AS NumApuntes " +
            "FROM Asientos AS a WHERE a.IdSociedadEjercicio = ?" +
            (filtro.Length == 0 ? "" : porNumero ? " AND a.IdAsiento = ?" : " AND a.Descripcion LIKE ?") + " ORDER BY a.FechaContable DESC, a.IdAsiento DESC";
        object?[] parametros = filtro.Length == 0 ? [contexto.IdSociedadEjercicio] : [contexto.IdSociedadEjercicio, porNumero ? numero : "%" + filtro + "%"];
        return await s.ConsultarAsync(sql, f => new AsientoParaEjemplo(f.Entero("IdAsiento"), f.Fecha("FechaContable"), f.Texto("Descripcion") ?? "", f.Entero("NumApuntes")), parametros);
    });

    /// <summary>Copia un asiento real en el ejemplo de la plantilla (fecha, descripción, apuntes y nombre de sus cuentas) para retocarlo.</summary>
    public async Task<Resultado<PlantillaAsiento>> CopiarAsientoEnEjemploAsync(PlantillaAsiento p, int idAsiento)
    {
        var asiento = await _motor.ObtenerAsync(idAsiento);
        if (asiento is null)
            return Resultado<PlantillaAsiento>.Fallo(new Error("Plantillas.AsientoNoEncontrado", $"El asiento {idAsiento} ya no existe.", null, "Se ha borrado o regenerado.", "Elige otro asiento."));
        var codigos = asiento.Apuntes.Select(a => a.CodigoCuenta.Trim()).Distinct().ToList();
        var nombres = await bd.EjecutarAsync(async s =>
        {
            var r = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var c in codigos)
                if (await s.EscalarAsync("SELECT TOP 1 Nombre FROM CuentasContables WHERE IdSociedadEjercicio = ? AND Codigo = ?", asiento.Contexto.IdSociedadEjercicio, c) is string n)
                    r[c] = n;
            return r;
        });
        var ejemplo = EjemploEditable.Leer(p.Ejemplo);
        var apuntes = asiento.Apuntes.OrderBy(a => a.Orden).Select(a => new ApunteEjemplo
        {
            Cuenta = a.CodigoCuenta.Trim(), Debe = a.Debe.Valor, Haber = a.Haber.Valor, Concepto = a.Descripcion, Documento = a.NumeroDocumento, Centro = a.IdCentroCoste,
        }).ToList();
        ejemplo.CopiarAsiento(asiento.FechaContable, asiento.Descripcion, apuntes, nombres, Math.Min(ejemplo.ApunteOrigen, apuntes.Count));
        return Resultado<PlantillaAsiento>.Correcto(p with { Ejemplo = ejemplo.Json(p.Origen, p.Datos.Select(d => d.Nombre)) });
    }

    // ---------- interno ----------

    private async Task<Error?> SinPermisoAsync() => await puedeEditar() ? null
        : new Error("Plantillas.SinPermiso", "Tu perfil no puede cambiar las plantillas de asiento.", null,
            "Cambiar Parámetros y tablas exige el permiso MANTENIMIENTO.EDITAR.", "Pide a quien administra los operadores que te dé ese permiso, o que haga el cambio.");

    private static Error Sistema(PlantillaAsiento p) =>
        new("Plantillas.Sistema", $"«{p.Nombre}» es una plantilla de sistema: no se desactiva ni se elimina.", p.ToString(),
            $"La necesita su proceso ({p.ClaveProceso}) para contabilizar.", "Si no quieres que contabilice algo, cambia sus líneas o sus condiciones (solo un administrador).");

    private static Error SoloAdministrador(PlantillaAsiento p) =>
        new("Plantillas.SoloAdministrador", $"«{p.Nombre}» es una plantilla de sistema: solo un administrador puede cambiarla.", p.ToString(),
            $"La ejecuta su proceso ({p.ClaveProceso}) y un cambio afecta a todo lo que contabiliza.",
            "Pide el cambio a un administrador (grupo Administradores, en Seguridad › Grupos y permisos).");

    /// <summary>Asientos numerados 1, 2… sin huecos y líneas en orden 1, 2… dentro de cada uno, conservando el orden en que vienen.</summary>
    public static IReadOnlyList<LineaPlantilla> Renumerar(IReadOnlyList<LineaPlantilla> lineas)
    {
        var numeros = lineas.Select(l => l.NumeroAsiento).Distinct().Order().ToList();
        return lineas.Select((l, i) => (l, i)).OrderBy(x => x.l.NumeroAsiento).ThenBy(x => x.i)
            .GroupBy(x => x.l.NumeroAsiento)
            .SelectMany(g => g.Select((x, k) => x.l with { NumeroAsiento = numeros.IndexOf(g.Key) + 1, Orden = k + 1 }))
            .ToList();
    }

    private static async Task InsertarDatosYLineasAsync(ISesionDatos s, int id, PlantillaAsiento p)
    {
        object Nulo(string? t) => string.IsNullOrWhiteSpace(t) ? DBNull.Value : t.Trim();
        var orden = 0;
        foreach (var d in p.Datos.OrderBy(d => d.Orden))
            await s.EjecutarAsync(
                "INSERT INTO PlantillasAsientoDatos (IdPlantillaAsiento, Orden, Nombre, Etiqueta, Tipo, ValorPropuesto, FiltroCuenta, Ayuda, Obligatorio) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?)",
                id, (short)++orden, d.Nombre.Trim(), string.IsNullOrWhiteSpace(d.Etiqueta) ? d.Nombre.Trim() : d.Etiqueta.Trim(), PlantillasJson.Codigo(d.Tipo),
                Nulo(d.ValorPropuesto), Nulo(d.FiltroCuenta), Nulo(d.Ayuda), d.Obligatorio);
        foreach (var l in Renumerar(p.Lineas))
            await s.EjecutarAsync(
                "INSERT INTO PlantillasAsientoLineas (IdPlantillaAsiento, NumeroAsiento, Orden, PorCadaApunte, FormulaCuenta, Lado, FormulaImporte, FormulaConcepto, FormulaCentro, Condicion) " +
                "VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
                id, (short)l.NumeroAsiento, (short)l.Orden, l.PorCadaApunte, l.Cuenta.Trim(), l.Lado.Trim(), l.Importe.Trim(), Nulo(l.Concepto), Nulo(l.Centro), Nulo(l.Condicion));
    }
}
