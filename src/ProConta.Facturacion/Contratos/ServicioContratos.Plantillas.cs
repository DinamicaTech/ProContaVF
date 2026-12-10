using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Resultados;
using ProConta.Seguridad.Permisos;

namespace ProConta.Facturacion.Contratos;

/// <summary>Cláusula propia que nace de pegar un contrato: su sección (ya creada si era nueva) y su texto.</summary>
public sealed record PropiaPegada(int IdBloque, string Nombre, string Texto);

/// <summary>
/// Mantenimiento de los tipos de contrato, sus secciones y sus cláusulas desde la ficha del contrato (propietario 2026-12-10 10:12 y 10:17; no hay
/// pantalla en Parámetros). Los cambios son permanentes en la BD: los contratos ya generados no cambian (guardan su texto) y los que están en
/// borrador los recogen. Todo pide el permiso de edición de Facturación.
/// </summary>
public sealed partial class ServicioContratos
{
    private const string SinPermiso = "No tienes permiso para cambiar las plantillas de contrato.";

    private async Task<Error?> PermisoAsync() =>
        await _autorizador.PuedeAsync(Acciones.FacturasEditar) ? null
            : new Error("Seguridad.SinPermiso", SinPermiso, null, "Cambiar tipos, secciones y cláusulas pide el permiso de edición de Facturación.", "Pídeselo a quien administra los permisos.");

    private static Error Fallo(string codigo, string mensaje, string? accion = null) => new("Contratos." + codigo, mensaje, null, null, accion);

    private async Task<Resultado<T>> Hacer<T>(Func<ISesionDatos, Task<Resultado<T>>> accion)
    {
        if (await PermisoAsync() is { } e) return Resultado<T>.Fallo(e);
        try { return await _bd.EnTransaccionAsync(accion); }
        catch (ExcepcionDatos ex) { return Resultado<T>.Fallo(ex.Error); }
    }

    /// <summary>Lo que hay que corregir en una cláusula antes de guardarla.</summary>
    public static IReadOnlyList<Error> Validar(ClausulaBiblioteca c)
    {
        var r = new List<Error>();
        if (string.IsNullOrWhiteSpace(c.Nombre)) r.Add(Fallo("SinNombre", "La cláusula no tiene nombre.", "Escribe un nombre corto para reconocerla en la lista (no sale en el documento)."));
        if (string.IsNullOrWhiteSpace(c.Texto)) r.Add(Fallo("SinTexto", "La cláusula no tiene texto.", "Escribe el texto tal como debe salir en el contrato."));
        if (CamposContrato.Desconocidos(c.Texto) is { Count: > 0 } d)
            r.Add(Fallo("CampoDesconocido", $"No conozco {(d.Count == 1 ? "el campo" : "los campos")} {string.Join(", ", d.Select(x => "{" + x + "}"))}.",
                "Elígelos de la lista «Insertar campo» o corrige cómo están escritos (mayúsculas y puntos incluidos)."));
        if (c.EsAutomatica && string.IsNullOrWhiteSpace(c.Condicion))
            r.Add(Fallo("SinCondicion", "Una cláusula automática necesita su condición.", "Elige en «Sale cuando» de qué depende que salga."));
        return r;
    }

    /// <summary>Crea (Id 0) o cambia una cláusula de un tipo. Si cambia de sección, pasa al final de la nueva.</summary>
    public Task<Resultado<int>> GuardarClausulaAsync(ClausulaBiblioteca c)
    {
        if (Validar(c) is { Count: > 0 } errores) return Task.FromResult(Resultado<int>.Fallo(errores));
        var condicion = c.EsAutomatica ? c.Condicion?.Trim() : null;
        return Hacer(async s =>
        {
            if (c.Id == 0) return Resultado<int>.Correcto(await RepositorioContratos.InsertarClausulaAsync(s, c with { Condicion = condicion }));
            var bloque = await s.EscalarAsync("SELECT IdBloqueContrato FROM ClausulasContrato WHERE IdClausulaContrato = ?", c.Id);
            if (bloque is not int actual) return Resultado<int>.Fallo(Fallo("NoExiste", "Esa cláusula ya no existe: otro operador la ha quitado.", "Cierra el editor y vuelve a abrir el contrato."));
            var orden = actual == c.IdBloque ? c.Orden
                : Convert.ToInt32(await s.EscalarAsync("SELECT MAX(Orden) FROM ClausulasContrato WHERE IdBloqueContrato = ?", c.IdBloque) is { } m and not DBNull ? m : 0) + 1;
            await s.EjecutarAsync("UPDATE ClausulasContrato SET IdBloqueContrato = ?, Clase = ?, Nombre = ?, Texto = ?, Condicion = ?, MarcadaPorDefecto = ?, Orden = ?, Provisional = False " +
                "WHERE IdClausulaContrato = ?", c.IdBloque, c.Clase, c.Nombre.Trim().Length > 120 ? c.Nombre.Trim()[..120] : c.Nombre.Trim(), c.Texto.Trim(), condicion,
                c.MarcadaPorDefecto, (short)orden, c.Id);
            return Resultado<int>.Correcto(c.Id);
        });
    }

    /// <summary>Quita una cláusula del tipo (deja de salir en los contratos en borrador; los generados no cambian).</summary>
    public Task<Resultado<int>> QuitarClausulaAsync(int id) => Hacer(async s =>
    {
        await s.EjecutarAsync("UPDATE ClausulasContrato SET EstaActiva = False WHERE IdClausulaContrato = ?", id);
        return Resultado<int>.Correcto(id);
    });

    /// <summary>Sube (-1) o baja (+1) una cláusula dentro de su sección.</summary>
    public Task<Resultado<int>> MoverClausulaAsync(int id, int sentido) => Hacer(async s =>
    {
        var bloque = Convert.ToInt32(await s.EscalarAsync("SELECT IdBloqueContrato FROM ClausulasContrato WHERE IdClausulaContrato = ?", id));
        var ids = await s.ConsultarAsync("SELECT IdClausulaContrato FROM ClausulasContrato WHERE IdBloqueContrato = ? AND EstaActiva = True ORDER BY Orden, IdClausulaContrato",
            f => f.Entero("IdClausulaContrato"), bloque);
        await Reordenar(s, "ClausulasContrato", "IdClausulaContrato", ids.ToList(), id, sentido);
        return Resultado<int>.Correcto(id);
    });

    private static async Task Reordenar(ISesionDatos s, string tabla, string clave, List<int> ids, int id, int sentido)
    {
        var i = ids.IndexOf(id);
        var j = i + Math.Sign(sentido);
        if (i < 0 || j < 0 || j >= ids.Count) return;
        (ids[i], ids[j]) = (ids[j], ids[i]);
        for (var k = 0; k < ids.Count; k++) await s.EjecutarAsync($"UPDATE {tabla} SET Orden = ? WHERE {clave} = ?", (short)(k + 1), ids[k]);
    }

    // ---------- secciones ----------

    public Task<Resultado<int>> CrearSeccionAsync(int idTipo, string titulo)
    {
        if (string.IsNullOrWhiteSpace(titulo)) return Task.FromResult(Resultado<int>.Fallo(Fallo("SinTitulo", "La sección no tiene título.", "Escribe el título tal como saldrá en el documento.")));
        return Hacer(async s =>
        {
            if (await SeccionConTitulo(s, idTipo, titulo, null) is not null)
                return Resultado<int>.Fallo(Fallo("SeccionRepetida", $"Este tipo ya tiene una sección «{titulo.Trim()}».", "Usa la que hay o elige otro título."));
            return Resultado<int>.Correcto(await RepositorioContratos.InsertarSeccionAsync(s, idTipo, titulo));
        });
    }

    private static async Task<int?> SeccionConTitulo(ISesionDatos s, int idTipo, string titulo, int? salvo)
    {
        var n = RepositorioContratos.Normalizar(titulo);
        return (await s.ConsultarAsync("SELECT IdBloqueContrato, Titulo FROM BloquesContrato WHERE IdTipoContrato = ?", f => (Id: f.Entero("IdBloqueContrato"), T: f.Texto("Titulo") ?? ""), idTipo))
            .Where(x => x.Id != salvo && RepositorioContratos.Normalizar(x.T) == n).Select(x => (int?)x.Id).FirstOrDefault();
    }

    public Task<Resultado<int>> RenombrarSeccionAsync(int id, string titulo)
    {
        if (string.IsNullOrWhiteSpace(titulo)) return Task.FromResult(Resultado<int>.Fallo(Fallo("SinTitulo", "La sección no tiene título.", "Escribe el título tal como saldrá en el documento.")));
        return Hacer(async s =>
        {
            var tipo = Convert.ToInt32(await s.EscalarAsync("SELECT IdTipoContrato FROM BloquesContrato WHERE IdBloqueContrato = ?", id));
            if (await SeccionConTitulo(s, tipo, titulo, id) is not null)
                return Resultado<int>.Fallo(Fallo("SeccionRepetida", $"Este tipo ya tiene una sección «{titulo.Trim()}».", "Elige otro título."));
            await s.EjecutarAsync("UPDATE BloquesContrato SET Titulo = ? WHERE IdBloqueContrato = ?", titulo.Trim(), id);
            return Resultado<int>.Correcto(id);
        });
    }

    /// <summary>Elimina una sección vacía: sin cláusulas del tipo ni propias de ningún contrato. Las del principio no se eliminan.</summary>
    public Task<Resultado<int>> EliminarSeccionAsync(int id) => Hacer(async s =>
    {
        if (await s.EscalarAsync("SELECT Especial FROM BloquesContrato WHERE IdBloqueContrato = ?", id) is string e && e.Trim().Length > 0)
            return Resultado<int>.Fallo(Fallo("SeccionFija", "Título, Reunidos y Manifiestan no se pueden eliminar: todo contrato empieza por ellas.", "Si no quieres que salga algo, quita sus cláusulas."));
        if (Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM ClausulasContrato WHERE IdBloqueContrato = ? AND EstaActiva = True", id)) > 0)
            return Resultado<int>.Fallo(Fallo("SeccionConClausulas", "La sección tiene cláusulas: solo se elimina una sección vacía.", "Quita antes sus cláusulas o muévelas a otra sección con el lápiz."));
        var propias = Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM ContratosAlquilerClausulasPropias WHERE IdBloqueContrato = ?", id));
        if (propias > 0)
            return Resultado<int>.Fallo(Fallo("SeccionConPropias", $"Hay {propias} cláusula{(propias == 1 ? "" : "s")} propia{(propias == 1 ? "" : "s")} de algún contrato en esta sección.",
                "Guarda antes esos contratos con sus cláusulas propias en otra sección."));
        // Las cláusulas quitadas antes que ningún contrato marcó se borran con la sección; si alguna está marcada en un contrato, la sección se queda.
        var marcadas = Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM ContratosAlquilerClausulas AS m INNER JOIN ClausulasContrato AS c ON m.IdClausulaContrato = c.IdClausulaContrato WHERE c.IdBloqueContrato = ?", id));
        if (marcadas > 0)
            return Resultado<int>.Fallo(Fallo("SeccionUsada", "Alguna cláusula que tuvo esta sección sigue marcada en un contrato.", "Renómbrala o déjala vacía: no sale en el documento si no tiene cláusulas."));
        await s.EjecutarAsync("DELETE FROM ClausulasContrato WHERE IdBloqueContrato = ?", id);
        await s.EjecutarAsync("DELETE FROM BloquesContrato WHERE IdBloqueContrato = ?", id);
        return Resultado<int>.Correcto(id);
    });

    /// <summary>Sube (-1) o baja (+1) una sección entre las numeradas de su tipo; las del principio no se mueven.</summary>
    public Task<Resultado<int>> MoverSeccionAsync(int id, int sentido) => Hacer(async s =>
    {
        var tipo = Convert.ToInt32(await s.EscalarAsync("SELECT IdTipoContrato FROM BloquesContrato WHERE IdBloqueContrato = ?", id));
        var ids = await s.ConsultarAsync("SELECT IdBloqueContrato FROM BloquesContrato WHERE IdTipoContrato = ? AND (Especial IS NULL OR Especial = '') ORDER BY Orden, IdBloqueContrato",
            f => f.Entero("IdBloqueContrato"), tipo);
        await Reordenar(s, "BloquesContrato", "IdBloqueContrato", ids.ToList(), id, sentido);
        return Resultado<int>.Correcto(id);
    });

    // ---------- tipos ----------

    /// <summary>
    /// Tipo nuevo: basado en otro (copia sus secciones, cláusulas y valores por defecto; cambiar la copia no cambia el original) o solo con las
    /// secciones Título, Reunidos y Manifiestan.
    /// </summary>
    public Task<Resultado<int>> CrearTipoAsync(string nombre, int? idBase)
    {
        if (string.IsNullOrWhiteSpace(nombre)) return Task.FromResult(Resultado<int>.Fallo(Fallo("SinNombre", "El tipo no tiene nombre.", "Escribe cómo se llamará, por ejemplo «Alquiler de plaza de garaje».")));
        return Hacer(async s =>
        {
            if (await TipoConNombre(s, nombre, null))
                return Resultado<int>.Fallo(Fallo("TipoRepetido", $"Ya hay un tipo «{nombre.Trim()}».", "Elige otro nombre."));
            return Resultado<int>.Correcto(await RepositorioContratos.CrearTipoAsync(s, nombre, idBase, idBase is not null));
        });
    }

    private static async Task<bool> TipoConNombre(ISesionDatos s, string nombre, int? salvo)
    {
        var n = RepositorioContratos.Normalizar(nombre);
        return (await s.ConsultarAsync("SELECT IdTipoContrato, Nombre FROM TiposContrato", f => (Id: f.Entero("IdTipoContrato"), N: f.Texto("Nombre") ?? "")))
            .Any(x => x.Id != salvo && RepositorioContratos.Normalizar(x.N) == n);
    }

    public Task<Resultado<int>> RenombrarTipoAsync(int id, string nombre)
    {
        if (string.IsNullOrWhiteSpace(nombre)) return Task.FromResult(Resultado<int>.Fallo(Fallo("SinNombre", "El tipo no tiene nombre.", "Escribe cómo se llamará.")));
        return Hacer(async s =>
        {
            if (await TipoConNombre(s, nombre, id)) return Resultado<int>.Fallo(Fallo("TipoRepetido", $"Ya hay un tipo «{nombre.Trim()}».", "Elige otro nombre."));
            await s.EjecutarAsync("UPDATE TiposContrato SET Nombre = ? WHERE IdTipoContrato = ?", nombre.Trim().Length > 60 ? nombre.Trim()[..60] : nombre.Trim(), id);
            return Resultado<int>.Correcto(id);
        });
    }

    /// <summary>Elimina un tipo sin contratos, con sus secciones y cláusulas.</summary>
    public Task<Resultado<int>> EliminarTipoAsync(int id) => Hacer(async s =>
    {
        var contratos = Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM ContratosAlquiler WHERE IdTipoContrato = ?", id));
        if (contratos > 0)
            return Resultado<int>.Fallo(Fallo("TipoConContratos", $"Hay {contratos} contrato{(contratos == 1 ? "" : "s")} de este tipo: solo se elimina un tipo sin contratos.",
                "Si ya no lo quieres usar, cámbiale el nombre o deja de elegirlo."));
        if (Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM TiposContrato WHERE EstaActivo = True AND IdTipoContrato <> ?", id)) == 0)
            return Resultado<int>.Fallo(Fallo("UltimoTipo", "Es el único tipo de contrato que queda.", "Crea antes otro tipo."));
        await s.EjecutarAsync("DELETE FROM ClausulasContrato WHERE IdBloqueContrato IN (SELECT IdBloqueContrato FROM BloquesContrato WHERE IdTipoContrato = ?)", id);
        await s.EjecutarAsync("DELETE FROM BloquesContrato WHERE IdTipoContrato = ?", id);
        await s.EjecutarAsync("DELETE FROM TiposContrato WHERE IdTipoContrato = ?", id);
        return Resultado<int>.Correcto(id);
    });

    // ---------- pegar un contrato ----------

    /// <summary>
    /// Aplica lo pegado: crea en el tipo las secciones que no existen y devuelve las cláusulas como propias del contrato, cada una en su sección.
    /// Con <paramref name="tambienEnTipo"/>, además las añade al tipo como fijas (y entonces no se devuelven como propias).
    /// </summary>
    public Task<Resultado<IReadOnlyList<PropiaPegada>>> AplicarPegadoAsync(int idTipo, AnalisisPegado analisis, bool tambienEnTipo) => Hacer(async s =>
    {
        var propias = new List<PropiaPegada>();
        foreach (var sec in analisis.Secciones)
        {
            var id = sec.IdExistente ?? await SeccionConTitulo(s, idTipo, sec.Titulo, null) ?? await RepositorioContratos.InsertarSeccionAsync(s, idTipo, sec.Titulo);
            foreach (var texto in sec.Clausulas)
            {
                var nombre = NombreDe(texto);
                if (tambienEnTipo) await RepositorioContratos.InsertarClausulaAsync(s, new ClausulaBiblioteca(0, "", id, ClasesClausula.Fija, nombre, texto, null, true, 0));
                else propias.Add(new PropiaPegada(id, nombre, texto));
            }
        }
        return Resultado<IReadOnlyList<PropiaPegada>>.Correcto(propias);
    });

    /// <summary>Nombre para la lista a partir del texto: sus primeras palabras.</summary>
    public static string NombreDe(string texto)
    {
        var t = (texto ?? "").Replace('\n', ' ').Trim();
        if (t.Length <= 60) return t;
        var corte = t.LastIndexOf(' ', 60);
        return t[..(corte > 20 ? corte : 60)] + "…";
    }
}
