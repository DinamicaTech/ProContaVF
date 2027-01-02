using System.Text.RegularExpressions;
using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Resultados;

namespace ProConta.WhatsApp;

/// <summary>Qué hace «Crear en Meta» con una plantilla en un idioma.</summary>
public enum AccionMeta { Ninguna, Crear, Cambiar }

/// <summary>Estado de una plantilla en un idioma, comparando su texto con lo leído de Meta.</summary>
public enum EstadoPlantillaIdioma { NoHaceFalta, Falta, EnRevision, Aprobada, Rechazada, Cambiada }

/// <summary>Una anotación del historial de una plantilla: qué se hizo, cuándo, quién y cómo quedó en Meta.</summary>
public sealed record AnotacionPlantilla(string Nombre, string Idioma, DateTime Fecha, string? Operador, string Accion, bool Correcto, string? Estado, string? Categoria,
    string? Motivo, string? Detalle)
{
    /// <summary>Una línea para la lista «Historial» de la pestaña.</summary>
    public string Texto
    {
        get
        {
            var partes = new List<string> { $"{Fecha:dd/MM/yyyy HH:mm}", Accion + (Correcto ? "" : " · no aceptado") };
            if (!string.IsNullOrWhiteSpace(Estado)) partes.Add(PlantillaWhatsApp.TextoEstado(Estado) + (string.IsNullOrWhiteSpace(Categoria) ? "" : $" ({Categoria})"));
            if (!string.IsNullOrWhiteSpace(Motivo)) partes.Add(Motivo);
            if (!string.IsNullOrWhiteSpace(Operador)) partes.Add(Operador);
            return string.Join(" · ", partes);
        }
    }
}

/// <summary>Texto de una plantilla en un idioma: el que vale ahora (el cambiado o, si no, el del programa), sus ejemplos y lo que hay en Meta.</summary>
public sealed record TextoPlantillaIdioma(string Idioma, string Cuerpo, IReadOnlyList<string> Ejemplos, bool Cambiado, string? EstadoMeta, string? CuerpoMeta, string? IdMeta = null,
    string? CategoriaMeta = null, string? MotivoMeta = null)
{
    /// <summary>Texto fijo de Meta (Autenticación): no se edita ni se compara con el de Meta.</summary>
    public bool TextoFijo { get; init; }

    /// <summary>Aprobada, en revisión, rechazada, que falta en Meta o cambiada aquí y sin enviar.</summary>
    public EstadoPlantillaIdioma Estado
    {
        get
        {
            if (EstadoMeta is null) return EstadoPlantillaIdioma.Falta;
            var estado = EstadoMeta.ToUpperInvariant() switch
            {
                "APPROVED" => EstadoPlantillaIdioma.Aprobada,
                "REJECTED" or "DISABLED" or "PAUSED" => EstadoPlantillaIdioma.Rechazada,
                _ => EstadoPlantillaIdioma.EnRevision,
            };
            return !TextoFijo && estado != EstadoPlantillaIdioma.Rechazada && CuerpoMeta is not null && PlantillasEditables.Normalizar(CuerpoMeta) != PlantillasEditables.Normalizar(Cuerpo)
                ? EstadoPlantillaIdioma.Cambiada : estado;
        }
    }
}

/// <summary>
/// Una fila de la pestaña «Plantillas» de la ficha de WhatsApp (integraciones/whatsapp E7a): una plantilla del programa o una propia, con sus idiomas, sus huecos
/// y el texto de cada idioma.
/// </summary>
public sealed record FilaPlantillaWhatsApp(string Nombre, string Grupo, string Uso, string Desde, bool CabeceraDocumento, bool Propia, bool Propuesta,
    IReadOnlyList<string> Idiomas, IReadOnlyList<HuecoCatalogo> Huecos, IReadOnlyDictionary<string, TextoPlantillaIdioma> Textos)
{
    /// <summary>Plantilla de Autenticación: el texto es el de Meta y no se cambia.</summary>
    public bool Autenticacion { get; init; }

    public EstadoPlantillaIdioma EstadoEn(string idioma) =>
        !Idiomas.Contains(idioma) ? EstadoPlantillaIdioma.NoHaceFalta : Textos.TryGetValue(idioma, out var t) ? t.Estado : EstadoPlantillaIdioma.Falta;

    /// <summary>Texto que trae el programa en ese idioma; null en las propias o si el programa no lo trae.</summary>
    public string? TextoBase(string idioma) => Propia ? null : CatalogoPlantillasWhatsApp.Buscar(Nombre)?.Textos.GetValueOrDefault(idioma);
}

/// <summary>Una plantilla propia para guardar: nombre, para qué, si lleva documento, sus idiomas y qué va en cada hueco.</summary>
public sealed record PlantillaPropia(string Nombre, string? Uso, bool CabeceraDocumento, IReadOnlyList<string> Idiomas, IReadOnlyList<string> Huecos);

/// <summary>
/// Plantillas de WhatsApp editables (integraciones/whatsapp E7a, propietario 2026-12-31 10:09-10:22): las del programa con su texto base, que se
/// puede cambiar por idioma y restaurar, y las propias para enviar a mano. El estado de cada idioma sale de la copia de las plantillas de Meta
/// (PlantillasWhatsApp). Nada va a Meta desde aquí: crearlas allí es la entrega 7b.
/// </summary>
public sealed partial class PlantillasEditables(IBaseDatos bd, Func<DateTime>? reloj = null, ServicioWhatsApp? whatsapp = null)
{
    /// <summary>Hay conexión con Meta para crear, cambiar y borrar plantillas (entrega 7b).</summary>
    public bool ConMeta => whatsapp is not null;

    /// <summary>Límite de Meta para el cuerpo de una plantilla.</summary>
    public const int LongitudMaxima = 1024;

    private DateTime Ahora => (reloj ?? (() => DateTime.Now))();

    /// <summary>Las plantillas del programa y las propias de la sociedad, con su texto vigente y su estado en Meta.</summary>
    public async Task<IReadOnlyList<FilaPlantillaWhatsApp>> CargarAsync(string idSociedad)
    {
        var (meta, textos, propias) = await bd.EjecutarAsync(async s => (await RepositorioWhatsApp.PlantillasAsync(s, idSociedad), await TextosAsync(s, idSociedad), await PropiasAsync(s, idSociedad)));
        TextoPlantillaIdioma Texto(string nombre, string idioma, string? base_, IReadOnlyList<string> ejemplosBase, bool fijo = false)
        {
            textos.TryGetValue((nombre.ToLowerInvariant(), idioma), out var guardado);
            if (fijo) guardado = null;
            // Un texto cambiado que ya no pasa las reglas de Meta se deja de usar y vale el del programa (propietario 2027-01-01 19:53: «Puedes pisar
            // textos cambiados por mí si hay que modificarlos para que pasen el filtro»). Los que pasan se respetan. No aplica a las propias, sin texto del programa.
            if (guardado is not null && base_ is not null && ValidarTexto(nombre, idioma, guardado.Cuerpo, guardado.Ejemplos) is not null) guardado = null;
            var enMeta = meta.FirstOrDefault(p => string.Equals(p.Nombre, nombre, StringComparison.OrdinalIgnoreCase) && p.EsDelIdioma(idioma));
            return new TextoPlantillaIdioma(idioma, guardado?.Cuerpo ?? base_ ?? "", guardado?.Ejemplos ?? ejemplosBase,
                guardado is not null && guardado.Cuerpo != base_, enMeta?.Estado, enMeta?.TextoCuerpo, enMeta?.IdMeta, enMeta?.Categoria, enMeta?.Motivo) { TextoFijo = fijo };
        }
        var filas = CatalogoPlantillasWhatsApp.Todas.Select(p =>
        {
            var ejemplos = p.Huecos.Select(h => h.Ejemplo).ToList();
            return new FilaPlantillaWhatsApp(p.Nombre, p.Grupo, p.Uso, p.Desde, p.CabeceraDocumento, false, p.Propuesta, p.Idiomas, p.Huecos,
                p.Idiomas.ToDictionary(i => i, i => Texto(p.Nombre, i, p.Textos.GetValueOrDefault(i), ejemplos, p.Autenticacion))) { Autenticacion = p.Autenticacion };
        }).ToList();
        filas.AddRange(propias.Select(p =>
        {
            var huecos = p.Huecos.Select(h => new HuecoCatalogo(h, "")).ToList();
            return new FilaPlantillaWhatsApp(p.Nombre, CatalogoPlantillasWhatsApp.GrupoPropias, p.Uso ?? "", "«Enviar plantilla…» de la ficha del tercero, de una reserva o del chat",
                p.CabeceraDocumento, true, false, p.Idiomas, huecos, p.Idiomas.ToDictionary(i => i, i => Texto(p.Nombre, i, null, [])));
        }));
        return filas;
    }

    /// <summary>Guarda el texto de una plantilla en un idioma. Si es igual al del programa y no es propia, borra el cambio.</summary>
    public async Task<Resultado> GuardarTextoAsync(string idSociedad, string nombre, string idioma, string cuerpo, IReadOnlyList<string> ejemplos, string operador)
    {
        cuerpo = (cuerpo ?? "").Trim();
        if (CatalogoPlantillasWhatsApp.EsAutenticacion(nombre))
            return Resultado.Fallo(new Error("WhatsApp.TextoFijo", $"El texto de «{nombre}» lo pone Meta y no se puede cambiar.", nombre,
                "Es una plantilla de Autenticación: Meta fija su texto en cada idioma.", "Cambia el texto de estancia_lista, el aviso que va justo antes."));
        if (ValidarTexto(nombre, idioma, cuerpo, ejemplos) is { } error) return Resultado.Fallo(error);
        var base_ = CatalogoPlantillasWhatsApp.Buscar(nombre)?.Textos.GetValueOrDefault(idioma);
        var ejemplosBase = CatalogoPlantillasWhatsApp.Buscar(nombre)?.Huecos.Select(h => h.Ejemplo).ToList();
        await bd.EnTransaccionAsync(async s =>
        {
            await s.EjecutarAsync("DELETE FROM TextosPlantillasWhatsApp WHERE IdSociedad = ? AND Nombre = ? AND Idioma = ?", idSociedad, nombre, idioma);
            if (cuerpo != base_ || ejemplosBase is null || !ejemplos.SequenceEqual(ejemplosBase))
                await s.EjecutarAsync("INSERT INTO TextosPlantillasWhatsApp (IdSociedad, Nombre, Idioma, Cuerpo, Ejemplos, FechaCambio, Operador) VALUES (?, ?, ?, ?, ?, ?, ?)",
                    idSociedad, nombre, idioma, cuerpo, string.Join("\n", ejemplos.Select(e => (e ?? "").Replace('\n', ' ').Trim())), Ahora, operador);
            return true;
        });
        return Resultado.Correcto();
    }

    /// <summary>Vuelve al texto del programa («Restaurar el texto del programa»).</summary>
    public Task RestaurarAsync(string idSociedad, string nombre, string idioma) =>
        bd.EjecutarAsync(s => s.EjecutarAsync("DELETE FROM TextosPlantillasWhatsApp WHERE IdSociedad = ? AND Nombre = ? AND Idioma = ?", idSociedad, nombre, idioma));

    /// <summary>Da de alta o cambia una plantilla propia (sin sus textos, que van con <see cref="GuardarTextoAsync"/>).</summary>
    public async Task<Resultado> GuardarPropiaAsync(string idSociedad, PlantillaPropia p, string operador, string? nombreAnterior = null)
    {
        var nombre = (p.Nombre ?? "").Trim();
        if (!NombreValido().IsMatch(nombre))
            return Resultado.Fallo(new Error("WhatsApp.NombrePlantilla", $"«{nombre}» no vale como nombre de plantilla.", nombre,
                "Meta solo admite minúsculas sin acentos, números y guion bajo, empezando por una letra.", "Escribe algo como «recordatorio_pago»."));
        if (CatalogoPlantillasWhatsApp.Buscar(nombre) is not null)
            return Resultado.Fallo(new Error("WhatsApp.NombreDelPrograma", $"«{nombre}» es una plantilla del programa.", nombre, null, "Elige otro nombre para tu plantilla."));
        if (p.Idiomas.Count == 0)
            return Resultado.Fallo(new Error("WhatsApp.SinIdiomas", "Marca al menos un idioma.", nombre, null, "Marca los idiomas en que quieres la plantilla."));
        return await bd.EnTransaccionAsync(async s =>
        {
            if (!string.Equals(nombre, nombreAnterior, StringComparison.OrdinalIgnoreCase) &&
                Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM PlantillasWhatsAppPropias WHERE IdSociedad = ? AND Nombre = ?", idSociedad, nombre) ?? 0) > 0)
                return Resultado.Fallo(new Error("WhatsApp.PlantillaRepetida", $"Ya hay una plantilla propia «{nombre}».", nombre, null, "Elige otro nombre."));
            var idiomas = string.Join(",", p.Idiomas);
            var huecos = string.Join("\n", p.Huecos.Select(h => (h ?? "").Replace('\n', ' ').Trim()));
            if (nombreAnterior is not null)
            {
                await s.EjecutarAsync("UPDATE PlantillasWhatsAppPropias SET Nombre = ?, Uso = ?, CabeceraDocumento = ?, Idiomas = ?, Huecos = ? WHERE IdSociedad = ? AND Nombre = ?",
                    nombre, p.Uso, p.CabeceraDocumento, idiomas, huecos, idSociedad, nombreAnterior);
                await s.EjecutarAsync("UPDATE TextosPlantillasWhatsApp SET Nombre = ? WHERE IdSociedad = ? AND Nombre = ?", nombre, idSociedad, nombreAnterior);
                // Los textos de los idiomas que se han quitado ya no sirven.
                foreach (var idioma in CatalogoPlantillasWhatsApp.Idiomas.Select(i => i.Codigo).Except(p.Idiomas))
                    await s.EjecutarAsync("DELETE FROM TextosPlantillasWhatsApp WHERE IdSociedad = ? AND Nombre = ? AND Idioma = ?", idSociedad, nombre, idioma);
            }
            else
                await s.EjecutarAsync("INSERT INTO PlantillasWhatsAppPropias (IdSociedad, Nombre, Uso, CabeceraDocumento, Idiomas, Huecos, FechaAlta, Operador) VALUES (?, ?, ?, ?, ?, ?, ?, ?)",
                    idSociedad, nombre, p.Uso, p.CabeceraDocumento, idiomas, huecos, Ahora, operador);
            return Resultado.Correcto();
        });
    }

    /// <summary>Borra una plantilla propia y sus textos (en Meta se borrará en la entrega 7b).</summary>
    public Task BorrarPropiaAsync(string idSociedad, string nombre) => bd.EnTransaccionAsync(async s =>
    {
        await s.EjecutarAsync("DELETE FROM TextosPlantillasWhatsApp WHERE IdSociedad = ? AND Nombre = ?", idSociedad, nombre);
        await s.EjecutarAsync("DELETE FROM PlantillasWhatsAppPropias WHERE IdSociedad = ? AND Nombre = ?", idSociedad, nombre);
        return true;
    });

    /// <summary>Qué haría «Crear en Meta» con esa plantilla en ese idioma: crearla, mandar el cambio o nada (ya está al día).</summary>
    public static AccionMeta AccionPara(FilaPlantillaWhatsApp fila, string idioma) => fila.EstadoEn(idioma) switch
    {
        EstadoPlantillaIdioma.Falta => AccionMeta.Crear,
        EstadoPlantillaIdioma.Cambiada => AccionMeta.Cambiar,
        EstadoPlantillaIdioma.Rechazada => fila.Textos.TryGetValue(idioma, out var t) && t.IdMeta is not null ? AccionMeta.Cambiar : AccionMeta.Crear,
        _ => AccionMeta.Ninguna,
    };

    /// <summary>
    /// Manda a Meta la plantilla en ese idioma con el texto guardado (integraciones/whatsapp E7b): la crea si falta, o manda el cambio si está
    /// cambiada o rechazada. En Utilidad, o en la categoría que Meta ya tenga para ese nombre. Después el estado sale de la nueva lectura de Meta.
    /// </summary>
    public async Task<Resultado<string>> EnviarAMetaAsync(string idSociedad, string nombre, string idioma, CancellationToken ct = default) =>
        await EnviarAMetaAsync(idSociedad, nombre, idioma, null, ct);

    /// <summary>Como <see cref="EnviarAMetaAsync(string, string, string, CancellationToken)"/>, y anota el envío y la respuesta en el historial.</summary>
    public async Task<Resultado<string>> EnviarAMetaAsync(string idSociedad, string nombre, string idioma, string? operador, CancellationToken ct = default)
    {
        var accion = (await CargarAsync(idSociedad)).FirstOrDefault(f => string.Equals(f.Nombre, nombre, StringComparison.OrdinalIgnoreCase)) is { } previa
            ? previa.EstadoEn(idioma) switch { EstadoPlantillaIdioma.Falta => AccionCrear, EstadoPlantillaIdioma.Rechazada => AccionReenviar, _ => AccionCambiar }
            : AccionCrear;
        var r = await EnviarSinAnotarAsync(idSociedad, nombre, idioma, ct);
        if (whatsapp is not null) await AnotarEnvioAsync(idSociedad, nombre, idioma, operador, accion, r.EsCorrecto ? null : r.Errores[0]);
        return r;
    }

    private async Task<Resultado<string>> EnviarSinAnotarAsync(string idSociedad, string nombre, string idioma, CancellationToken ct)
    {
        if (whatsapp is null)
            return Resultado<string>.Fallo(new Error("WhatsApp.SinMeta", "No hay conexión con Meta en esta pantalla.", nombre, null, "Abre la pantalla desde Parámetros y tablas › Integraciones."));
        var fila = (await CargarAsync(idSociedad)).FirstOrDefault(f => string.Equals(f.Nombre, nombre, StringComparison.OrdinalIgnoreCase));
        if (fila is null || !fila.Textos.TryGetValue(idioma, out var texto))
            return Resultado<string>.Fallo(new Error("WhatsApp.PlantillaDesconocida", $"No encuentro «{nombre}» en {CatalogoPlantillasWhatsApp.NombreIdioma(idioma).ToLowerInvariant()}.", nombre, null, "Vuelve a abrir la pantalla."));
        if (ValidarTexto(nombre, idioma, texto.Cuerpo, texto.Ejemplos) is { } error) return Resultado<string>.Fallo(error);
        // Meta exige la misma categoría en todos los idiomas de un nombre (error 2388026, 2027-01-01): si ya tiene otra, se usa esa.
        var categoria = await bd.EjecutarAsync(async s => (await RepositorioWhatsApp.PlantillasAsync(s, idSociedad))
            .Where(m => string.Equals(m.Nombre, fila.Nombre, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(m.Categoria))
            .Select(m => m.Categoria.ToUpperInvariant()).FirstOrDefault());
        if (fila.Autenticacion) categoria = CatalogoPlantillasWhatsApp.CategoriaAutenticacion;
        var p = new PlantillaParaMeta(fila.Nombre, idioma, fila.CabeceraDocumento, texto.Cuerpo, texto.Ejemplos, categoria ?? "UTILITY");
        var registro = $"{fila.Nombre} · {CatalogoPlantillasWhatsApp.NombreIdioma(idioma)}";
        switch (AccionPara(fila, idioma))
        {
            case AccionMeta.Crear:
                var c = await whatsapp.CrearPlantillaEnMetaAsync(idSociedad, p, ct);
                return c.EsCorrecto ? Resultado<string>.Correcto($"{registro}: creada en Meta ({PlantillaWhatsApp.TextoEstado(c.Valor.Estado)}).") : Resultado<string>.Fallo(c.Errores);
            case AccionMeta.Cambiar:
                var r = await whatsapp.CambiarPlantillaEnMetaAsync(idSociedad, texto.IdMeta!, p, ct);
                return r.EsCorrecto ? Resultado<string>.Correcto($"{registro}: cambio enviado a Meta, vuelve a revisión.") : Resultado<string>.Fallo(r.Errores);
            default:
                return Resultado<string>.Correcto($"{registro}: ya está en Meta con este texto.");
        }
    }

    /// <summary>Borra en Meta una plantilla propia (todos sus idiomas).</summary>
    public async Task<Resultado> BorrarEnMetaAsync(string idSociedad, string nombre, CancellationToken ct = default, string? operador = null)
    {
        if (whatsapp is null) return Resultado.Correcto();
        var r = await whatsapp.BorrarPlantillaEnMetaAsync(idSociedad, nombre, ct);
        await AnotarAsync(idSociedad, new AnotacionPlantilla(nombre, "", Ahora, operador, AccionBorrar, r.EsCorrecto, null, null,
            r.EsCorrecto ? null : r.Errores[0].Mensaje, r.EsCorrecto ? null : r.Errores[0].DetalleTecnico));
        return r;
    }

    // ---------- historial (propietario 2027-01-02 09:12-09:13) ----------

    public const string AccionCrear = "Crear", AccionReenviar = "Reenviar", AccionCambiar = "Cambiar", AccionBorrar = "Borrar",
        AccionLeer = "Leer", AccionLeerAlAbrir = "Leer al abrir";

    /// <summary>
    /// Lee de Meta todas las plantillas y anota en el historial cómo queda cada plantilla e idioma. A mano (<paramref name="siempre"/>) anota todas;
    /// al abrir la pestaña, solo las que cambian de estado, categoría o motivo, para no llenar el historial. Con <paramref name="solo"/>, solo esa celda.
    /// </summary>
    public async Task<Resultado> LeerDeMetaAsync(string idSociedad, string? operador, bool siempre, (string Nombre, string Idioma)? solo = null, CancellationToken ct = default)
    {
        if (whatsapp is null) return Resultado.Fallo(new Error("WhatsApp.SinMeta", "No hay conexión con Meta en esta pantalla.", null, null, "Abre la pantalla desde Parámetros y tablas › Integraciones."));
        var antes = await bd.EjecutarAsync(s => RepositorioWhatsApp.PlantillasAsync(s, idSociedad));
        var r = await whatsapp.ActualizarPlantillasAsync(idSociedad, ct);
        if (!r.EsCorrecto)
        {
            if (siempre && solo is { } c)
                await AnotarAsync(idSociedad, new AnotacionPlantilla(c.Nombre, c.Idioma, Ahora, operador, AccionLeer, false, null, null, r.Errores[0].Mensaje, r.Errores[0].DetalleTecnico));
            return Resultado.Fallo(r.Errores);
        }
        var despues = r.Valor;
        static PlantillaWhatsApp? Buscar(IEnumerable<PlantillaWhatsApp> l, string n, string i) =>
            l.FirstOrDefault(p => string.Equals(p.Nombre, n, StringComparison.OrdinalIgnoreCase) && p.EsDelIdioma(i));
        var celdas = (await CargarAsync(idSociedad)).SelectMany(f => f.Idiomas.Select(i => (f.Nombre, Idioma: i)))
            .Distinct().Where(c => solo is null || (string.Equals(c.Nombre, solo.Value.Nombre, StringComparison.OrdinalIgnoreCase) && c.Idioma == solo.Value.Idioma)).ToList();
        foreach (var (n, i) in celdas)
        {
            var a = Buscar(antes, n, i);
            var d = Buscar(despues, n, i);
            var cambia = a?.Estado != d?.Estado || a?.Categoria != d?.Categoria || a?.Motivo != d?.Motivo;
            if (siempre || cambia)
                await AnotarAsync(idSociedad, new AnotacionPlantilla(n, i, Ahora, siempre ? operador : null, siempre ? AccionLeer : AccionLeerAlAbrir, true,
                    d?.Estado, d?.Categoria, d is null ? "No está en Meta." : d.Motivo, null));
        }
        return Resultado.Correcto();
    }

    /// <summary>Las anotaciones de una plantilla en un idioma (y las que valen para todos sus idiomas), la más reciente primero.</summary>
    public Task<IReadOnlyList<AnotacionPlantilla>> HistorialAsync(string idSociedad, string nombre, string idioma) =>
        bd.EjecutarAsync(s => s.ConsultarAsync(
            "SELECT Nombre, Idioma, Fecha, Operador, Accion, Correcto, Estado, Categoria, Motivo, Detalle FROM HistorialPlantillasWhatsApp " +
            "WHERE IdSociedad = ? AND Nombre = ? AND (Idioma = ? OR Idioma = '') ORDER BY Fecha DESC, IdHistorialPlantillaWhatsApp DESC",
            f => new AnotacionPlantilla(f.Texto("Nombre") ?? "", f.Texto("Idioma") ?? "", f.Fecha("Fecha"), f.Texto("Operador"), f.Texto("Accion") ?? "",
                f.Logico("Correcto"), f.Texto("Estado"), f.Texto("Categoria"), f.Texto("Motivo"), f.Texto("Detalle")), idSociedad, nombre, idioma));

    private async Task AnotarEnvioAsync(string idSociedad, string nombre, string idioma, string? operador, string accion, Error? error)
    {
        // Tras enviar, el servicio ya ha vuelto a leer la lista: el estado que queda es la respuesta de Meta (a veces rechaza al momento).
        var d = (await bd.EjecutarAsync(s => RepositorioWhatsApp.PlantillasAsync(s, idSociedad)))
            .FirstOrDefault(p => string.Equals(p.Nombre, nombre, StringComparison.OrdinalIgnoreCase) && p.EsDelIdioma(idioma));
        await AnotarAsync(idSociedad, new AnotacionPlantilla(nombre, idioma, Ahora, operador, accion, error is null, d?.Estado, d?.Categoria,
            error is null ? d?.Motivo : error.Mensaje, error?.DetalleTecnico));
    }

    private Task AnotarAsync(string idSociedad, AnotacionPlantilla a) =>
        bd.EjecutarAsync(s => s.EjecutarAsync(
            "INSERT INTO HistorialPlantillasWhatsApp (IdSociedad, Nombre, Idioma, Fecha, Operador, Accion, Correcto, Estado, Categoria, Motivo, Detalle) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
            idSociedad, RepositorioWhatsApp.Recortar(a.Nombre, 255), RepositorioWhatsApp.Recortar(a.Idioma, 15), a.Fecha, RepositorioWhatsApp.Recortar(a.Operador, 100),
            RepositorioWhatsApp.Recortar(a.Accion, 30), a.Correcto, RepositorioWhatsApp.Recortar(a.Estado, 30), RepositorioWhatsApp.Recortar(a.Categoria, 30),
            RepositorioWhatsApp.Recortar(a.Motivo, 255), a.Detalle));

    /// <summary>
    /// Lo que Meta exige al cuerpo: que no esté vacío ni pase de 1024 caracteres, que los huecos vayan seguidos desde {{1}}, que no empiece ni acabe
    /// en un hueco y que cada hueco tenga su ejemplo. Null si vale.
    /// </summary>
    public static Error? ValidarTexto(string nombre, string idioma, string cuerpo, IReadOnlyList<string> ejemplos)
    {
        var registro = $"{nombre} · {CatalogoPlantillasWhatsApp.NombreIdioma(idioma)}";
        // El texto de una de Autenticación es el de Meta: no pasa por nuestras reglas (empieza en el código en inglés e italiano).
        if (CatalogoPlantillasWhatsApp.EsAutenticacion(nombre)) return null;
        if (string.IsNullOrWhiteSpace(cuerpo))
            return new Error("WhatsApp.CuerpoVacio", "El texto está vacío.", registro, null, "Escribe el texto de la plantilla.");
        if (cuerpo.Length > LongitudMaxima)
            return new Error("WhatsApp.CuerpoLargo", $"El texto tiene {cuerpo.Length} caracteres y Meta admite {LongitudMaxima}.", registro, null, "Acórtalo.");
        var numeros = Huecos(cuerpo);
        var distintos = numeros.Distinct().Order().ToList();
        if (distintos.Count > 0 && (distintos[0] != 1 || distintos[^1] != distintos.Count))
            return new Error("WhatsApp.HuecosSaltados", $"Los huecos tienen que ir seguidos desde {{{{1}}}}; hay {string.Join(", ", distintos.Select(n => $"{{{{{n}}}}}"))}.", registro,
                "Meta rechaza las plantillas con huecos que se saltan un número.", "Renumera los huecos: {{1}}, {{2}}, {{3}}…");
        var limpio = cuerpo.Trim();
        // Meta (error 2388299, 2027-01-01) no admite un hueco al principio ni al final aunque solo lo rodeen signos o espacios: «…Un saludo, {{5}}.» acaba en hueco.
        var nucleo = Bordes().Replace(limpio, "");
        if (Hueco().Match(nucleo) is { Success: true, Index: 0 } || Hueco().Matches(nucleo).LastOrDefault() is { } ultimo && ultimo.Index + ultimo.Length == nucleo.Length)
            return new Error("WhatsApp.HuecoEnBorde", "El texto no puede empezar ni acabar en un hueco, aunque lleve un signo delante o detrás.", registro,
                "Meta lo rechaza («Las variables no pueden estar al principio ni al final de la plantilla»); un punto después del hueco no basta.",
                "Pon palabras fijas antes del primer hueco y después del último, como «Hola, {{1}}, soy {{5}}. … Un saludo.».");
        // Regla de Meta descubierta el 2027-01-01 (integraciones/whatsapp): cada hueco necesita bastante texto fijo alrededor (error 2388293).
        var palabras = PalabrasFijas(limpio);
        var minimo = PalabrasPorHueco * distintos.Count;
        if (distintos.Count > 0 && palabras < minimo)
            return new Error("WhatsApp.PocasPalabras", $"Hay {distintos.Count} huecos y solo {palabras} palabras fijas: faltan {minimo - palabras}.", registro,
                $"Meta rechaza las plantillas con demasiados huecos para su longitud; hace falta al menos unas {PalabrasPorHueco} palabras fijas por hueco.",
                "Alarga el texto con palabras fijas o quita algún hueco.");
        for (var i = 0; i < distintos.Count; i++)
            if (i >= ejemplos.Count || string.IsNullOrWhiteSpace(ejemplos[i]))
                return new Error("WhatsApp.SinEjemplo", $"Falta el ejemplo de {{{{{i + 1}}}}}.", registro, "Meta pide un ejemplo de cada hueco para revisar la plantilla.", "Escribe el ejemplo en la tabla de huecos.");
        return null;
    }

    /// <summary>Palabras fijas por hueco que hacen falta (Meta, error 2388293; pasan las del programa con 3 o más y fallaban las de menos).</summary>
    public const int PalabrasPorHueco = 3;

    /// <summary>Las palabras del texto sin contar los huecos.</summary>
    public static int PalabrasFijas(string cuerpo) => Palabra().Matches(Hueco().Replace(cuerpo ?? "", " ")).Count;

    /// <summary>Los números de los huecos {{n}} del texto, en orden de aparición.</summary>
    public static IReadOnlyList<int> Huecos(string cuerpo) => Hueco().Matches(cuerpo ?? "").Select(m => int.Parse(m.Groups[1].Value)).ToList();

    /// <summary>El texto con cada hueco sustituido por su ejemplo (vista previa).</summary>
    public static string Rellenar(string cuerpo, IReadOnlyList<string> ejemplos) =>
        Hueco().Replace(cuerpo ?? "", m => int.Parse(m.Groups[1].Value) is var n && n >= 1 && n <= ejemplos.Count && !string.IsNullOrEmpty(ejemplos[n - 1]) ? ejemplos[n - 1] : m.Value);

    internal static string Normalizar(string texto) => Regex.Replace((texto ?? "").Trim(), @"\s+", " ");

    private sealed record TextoGuardado(string Cuerpo, IReadOnlyList<string> Ejemplos);

    private static async Task<Dictionary<(string, string), TextoGuardado>> TextosAsync(ISesionDatos s, string idSociedad) =>
        (await s.ConsultarAsync("SELECT Nombre, Idioma, Cuerpo, Ejemplos FROM TextosPlantillasWhatsApp WHERE IdSociedad = ?",
            f => (Clave: ((f.Texto("Nombre") ?? "").ToLowerInvariant(), f.Texto("Idioma") ?? ""), Texto: new TextoGuardado(f.Texto("Cuerpo") ?? "", Lineas(f.Texto("Ejemplos")))), idSociedad))
        .ToDictionary(x => x.Clave, x => x.Texto);

    private static Task<IReadOnlyList<PlantillaPropia>> PropiasAsync(ISesionDatos s, string idSociedad) =>
        s.ConsultarAsync("SELECT Nombre, Uso, CabeceraDocumento, Idiomas, Huecos FROM PlantillasWhatsAppPropias WHERE IdSociedad = ? ORDER BY Nombre",
            f => new PlantillaPropia(f.Texto("Nombre") ?? "", f.Texto("Uso"), f.Logico("CabeceraDocumento"),
                (f.Texto("Idiomas") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries), Lineas(f.Texto("Huecos"))), idSociedad);

    private static IReadOnlyList<string> Lineas(string? texto) => string.IsNullOrEmpty(texto) ? [] : texto.Split('\n').Select(l => l.TrimEnd('\r')).ToList();

    [GeneratedRegex(@"\{\{\s*(\d+)\s*\}\}")]
    private static partial Regex Hueco();

    [GeneratedRegex(@"^[^\p{L}\p{N}{]+|[^\p{L}\p{N}}]+$")]
    private static partial Regex Bordes();

    [GeneratedRegex(@"[\p{L}\p{N}][\p{L}\p{N}'’\-]*")]
    private static partial Regex Palabra();

    [GeneratedRegex("^[a-z][a-z0-9_]{0,511}$")]
    private static partial Regex NombreValido();
}
