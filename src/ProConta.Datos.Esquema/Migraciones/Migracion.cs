using System.Security.Cryptography;
using System.Text;
using ProConta.Datos.Persistencia;

namespace ProConta.Datos.Esquema.Migraciones;

/// <summary>
/// Cambio de estructura versionado. Su identificador lleva la fecha y hora en que se diseñó
/// (<c>yyyyMMdd_HHmm_NOMBRE</c>) y su orden es <c>yyMMddNNN</c>, como las migraciones heredadas.
/// Cada paso comprueba si ya está hecho, así que repetir una migración es inocuo.
/// </summary>
public sealed class Migracion
{
    public Migracion(string id, int orden, string descripcion, string nodoSolicitante, params PasoMigracion[] pasos)
    {
        if (!System.Text.RegularExpressions.Regex.IsMatch(id, @"^\d{8}_\d{4}_[A-Z0-9_]+$"))
            throw new ArgumentException($"El identificador «{id}» no sigue el formato yyyyMMdd_HHmm_NOMBRE.", nameof(id));
        if (pasos.Length == 0) throw new ArgumentException("Una migración necesita al menos un paso.", nameof(pasos));
        Id = id;
        Orden = orden;
        Descripcion = descripcion;
        NodoSolicitante = nodoSolicitante;
        Pasos = pasos;
        Hash = CalcularHash();
    }

    public string Id { get; }
    public int Orden { get; }
    public string Descripcion { get; }

    /// <summary>Nodo de docs que pidió el cambio con su línea «Derived from».</summary>
    public string NodoSolicitante { get; }

    public IReadOnlyList<PasoMigracion> Pasos { get; }

    /// <summary>
    /// Comprobación previa opcional: se ejecuta para todas las pendientes antes de hacer la copia y de
    /// cambiar nada; si devuelve un error, la actualización no empieza.
    /// </summary>
    public Func<ISesionDatos, ContextoMigracion, Task<Nucleo.Resultados.Error?>>? Precondicion { get; init; }

    /// <summary>
    /// Pasos de migraciones anteriores que esta deshace a propósito (por ejemplo, un índice que sustituye por otro), como
    /// «IdMigracion» y la descripción del paso. Una vez aplicada esta, el diagnóstico deja de exigir esos pasos y no toma
    /// la migración anterior por una a medias. No forma parte del hash.
    /// </summary>
    public IReadOnlyList<(string IdMigracion, string DescripcionPaso)> Retira { get; init; } = [];

    /// <summary>
    /// Descripciones de las tablas y campos que crea (la propiedad Description de Access, que recoge el diccionario). El actualizador
    /// las escribe con DAO al terminar la migración; no forman parte del hash.
    /// </summary>
    public IReadOnlyList<DescripcionEsquema> Descripciones { get; init; } = [];

    /// <summary>SHA-256 de la definición: identifica la migración aplicada aunque cambie su texto descriptivo.</summary>
    public string Hash { get; }

    private string CalcularHash()
    {
        var texto = new StringBuilder(Id).Append('\n');
        foreach (var paso in Pasos) texto.Append(paso.Firma).Append('\n');
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(texto.ToString())));
    }

    public override string ToString() => Id;
}

/// <summary>
/// Datos que recibe una migración al aplicarse: parámetros de la instalación (por ejemplo, el
/// fichero de origen de un catálogo que estaba vinculado), indicados al ejecutar el ActualizadorEsquema.
/// </summary>
public sealed record ContextoMigracion(IReadOnlyDictionary<string, string> Parametros)
{
    public static readonly ContextoMigracion Vacio = new(new Dictionary<string, string>());

    public string? Parametro(string nombre) => Parametros.TryGetValue(nombre, out var valor) && !string.IsNullOrWhiteSpace(valor) ? valor : null;

    /// <summary>Ruta de la BD que se actualiza (la fija el ActualizadorEsquema); null fuera de una actualización.</summary>
    public string? RutaBd { get; init; }

    /// <summary>
    /// Lo que un paso quiere que sepa el operador sin impedir la actualización: el ActualizadorEsquema lo devuelve en los avisos de su informe
    /// y el arranque lo enseña al terminar.
    /// </summary>
    public IList<string> Avisos { get; init; } = new List<string>();
}

/// <summary>Paso idempotente de una migración.</summary>
public abstract class PasoMigracion
{
    /// <summary>Texto descriptivo para el registro de la migración.</summary>
    public abstract string Descripcion { get; }

    /// <summary>Texto estable que define el paso; entra en el hash de la migración.</summary>
    public abstract string Firma { get; }

    public abstract Task<bool> YaAplicadoAsync(ISesionDatos sesion, EsquemaFisico esquema);

    public abstract Task AplicarAsync(ISesionDatos sesion, ContextoMigracion contexto);

    /// <summary>
    /// ¿Es un paso de datos (rellena o corrige filas)? Su comprobación solo sirve para no repetirlo al aplicar la migración: los datos
    /// cambian después con el uso, así que el diagnóstico de arranque no la vuelve a mirar en una migración ya aplicada (datos/esquema
    /// 2026-12-17). Los pasos de estructura (tablas, columnas, índices, relaciones) sí se comprueban siempre.
    /// </summary>
    public virtual bool EsDeDatos => false;
}

/// <summary>Crea una tabla si no existe. <c>sql</c> es el CREATE TABLE completo.</summary>
public sealed class CrearTabla(string tabla, string sql) : PasoMigracion
{
    public override string Descripcion => $"Crear la tabla {tabla}";
    public override string Firma => sql;
    public override Task<bool> YaAplicadoAsync(ISesionDatos sesion, EsquemaFisico esquema) =>
        Task.FromResult(esquema.Tabla(tabla) is { EsVinculada: false });
    public override Task AplicarAsync(ISesionDatos sesion, ContextoMigracion contexto) => sesion.EjecutarAsync(sql);
}

/// <summary>Añade una columna si no existe (<c>definicion</c>: «TEXT(50) NOT NULL», «YESNO»…).</summary>
public sealed class AnadirColumna(string tabla, string columna, string definicion) : PasoMigracion
{
    public override string Descripcion => $"Añadir {tabla}.{columna}";
    public override string Firma => $"ALTER TABLE [{tabla}] ADD COLUMN [{columna}] {definicion}";
    public override Task<bool> YaAplicadoAsync(ISesionDatos sesion, EsquemaFisico esquema) =>
        Task.FromResult(esquema.ExisteColumna(tabla, columna));
    public override Task AplicarAsync(ISesionDatos sesion, ContextoMigracion contexto) => sesion.EjecutarAsync(Firma);
}

/// <summary>
/// Elimina una columna si existe, con sus datos. Antes quita los índices (salvo la clave primaria) que la usan, porque Access
/// no deja borrar una columna indexada, y las relaciones de esta tabla hacia otras que la usan. Una columna de la clave primaria
/// o a la que apunten relaciones de otras tablas no se quita así: el paso falla con el error de Access y la migración se queda
/// sin aplicar.
/// </summary>
public sealed class QuitarColumna(string tabla, string columna) : PasoMigracion
{
    public override string Descripcion => $"Quitar {tabla}.{columna}";
    public override string Firma => $"ALTER TABLE [{tabla}] DROP COLUMN [{columna}]";
    public override Task<bool> YaAplicadoAsync(ISesionDatos sesion, EsquemaFisico esquema) =>
        Task.FromResult(esquema.Tabla(tabla) is not null && !esquema.ExisteColumna(tabla, columna));
    public override async Task AplicarAsync(ISesionDatos sesion, ContextoMigracion contexto)
    {
        var t = sesion.LeerEsquema().Tabla(tabla);
        if (t?.Columna(columna) is null) return;
        foreach (var relacion in t.Relaciones.Where(r => r.Columnas.Contains(columna, StringComparer.OrdinalIgnoreCase)))
            await sesion.EjecutarAsync($"ALTER TABLE [{tabla}] DROP CONSTRAINT [{relacion.Nombre}]");
        foreach (var indice in t.Indices.Where(i => !i.EsClavePrimaria && i.Columnas.Contains(columna, StringComparer.OrdinalIgnoreCase)))
            await sesion.EjecutarAsync($"DROP INDEX [{indice.Nombre}] ON [{tabla}]");
        await sesion.EjecutarAsync(Firma);
    }
}

/// <summary>
/// Añade una columna obligatoria con valor por defecto a una tabla con filas: Access deja a null las
/// filas existentes aunque la columna sea NOT NULL, así que se añade, se rellena y después se exige.
/// Si la columna ya existe pero admite nulos (intento anterior a medias), se completa.
/// </summary>
public sealed class AnadirColumnaObligatoria(string tabla, string columna, string tipo, string valorPorDefecto) : PasoMigracion
{
    public override string Descripcion => $"Añadir {tabla}.{columna} obligatoria (por defecto {valorPorDefecto})";
    public override string Firma => $"ALTER TABLE [{tabla}] ADD COLUMN [{columna}] {tipo} DEFAULT {valorPorDefecto}; UPDATE [{tabla}] SET [{columna}] = {valorPorDefecto} WHERE [{columna}] IS NULL; ALTER TABLE [{tabla}] ALTER COLUMN [{columna}] {tipo} NOT NULL DEFAULT {valorPorDefecto}";
    public override Task<bool> YaAplicadoAsync(ISesionDatos sesion, EsquemaFisico esquema) =>
        Task.FromResult(esquema.Tabla(tabla)?.Columna(columna) is { AdmiteNulos: false });
    public override async Task AplicarAsync(ISesionDatos sesion, ContextoMigracion contexto)
    {
        if (!sesion.LeerEsquema().ExisteColumna(tabla, columna))
            await sesion.EjecutarAsync($"ALTER TABLE [{tabla}] ADD COLUMN [{columna}] {tipo} DEFAULT {valorPorDefecto}");
        await sesion.EjecutarAsync($"UPDATE [{tabla}] SET [{columna}] = {valorPorDefecto} WHERE [{columna}] IS NULL");
        await sesion.EjecutarAsync($"ALTER TABLE [{tabla}] ALTER COLUMN [{columna}] {tipo} NOT NULL DEFAULT {valorPorDefecto}");
    }
}

/// <summary>Crea un índice si no existe. <c>sql</c> es el CREATE [UNIQUE] INDEX completo.</summary>
public sealed class CrearIndice(string tabla, string indice, string sql) : PasoMigracion
{
    public override string Descripcion => $"Crear el índice {indice} de {tabla}";
    public override string Firma => sql;
    public override Task<bool> YaAplicadoAsync(ISesionDatos sesion, EsquemaFisico esquema) =>
        Task.FromResult(esquema.ExisteIndice(tabla, indice));
    public override Task AplicarAsync(ISesionDatos sesion, ContextoMigracion contexto) => sesion.EjecutarAsync(sql);
}

/// <summary>Quita el vínculo de una tabla vinculada (no toca la BD de destino del vínculo).</summary>
public sealed class QuitarVinculo(string tabla) : PasoMigracion
{
    public override string Descripcion => $"Quitar el vínculo de la tabla {tabla}";
    public override string Firma => $"DROP LINK [{tabla}]";
    public override Task<bool> YaAplicadoAsync(ISesionDatos sesion, EsquemaFisico esquema) =>
        Task.FromResult(esquema.Tabla(tabla) is not { EsVinculada: true });
    public override Task AplicarAsync(ISesionDatos sesion, ContextoMigracion contexto) => sesion.EjecutarAsync($"DROP TABLE [{tabla}]");
}

/// <summary>
/// Paso de DDL particular (relaciones, columnas obligatorias, tablas provisionales), con su propia comprobación de «ya hecho» sobre la
/// estructura. Un paso que rellena o corrige datos es un <see cref="PasoDatos"/>.
/// </summary>
public sealed class PasoPersonalizado(
    string descripcion,
    string firma,
    Func<ISesionDatos, EsquemaFisico, Task<bool>> yaAplicado,
    Func<ISesionDatos, ContextoMigracion, Task> aplicar) : PasoMigracion
{
    public override string Descripcion => descripcion;
    public override string Firma => firma;
    public override Task<bool> YaAplicadoAsync(ISesionDatos sesion, EsquemaFisico esquema) => yaAplicado(sesion, esquema);
    public override Task AplicarAsync(ISesionDatos sesion, ContextoMigracion contexto) => aplicar(sesion, contexto);
}

/// <summary>
/// Paso de datos: rellena o corrige filas, con su propia comprobación de «ya hecho» para no repetirlo. Una vez aplicada la migración, el
/// diagnóstico de arranque no vuelve a mirar esa comprobación (<see cref="PasoMigracion.EsDeDatos"/>): que el operador deje después un
/// dato como estaba antes no hace la migración incompleta ni impide abrir la base de datos (datos/esquema 2026-12-17).
/// </summary>
public sealed class PasoDatos(
    string descripcion,
    string firma,
    Func<ISesionDatos, EsquemaFisico, Task<bool>> yaAplicado,
    Func<ISesionDatos, ContextoMigracion, Task> aplicar) : PasoMigracion
{
    public override string Descripcion => descripcion;
    public override string Firma => firma;
    public override bool EsDeDatos => true;
    public override Task<bool> YaAplicadoAsync(ISesionDatos sesion, EsquemaFisico esquema) => yaAplicado(sesion, esquema);
    public override Task AplicarAsync(ISesionDatos sesion, ContextoMigracion contexto) => aplicar(sesion, contexto);
}
