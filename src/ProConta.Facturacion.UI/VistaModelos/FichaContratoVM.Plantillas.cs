using System.Windows.Input;
using ProConta.Facturacion.Contratos;
using ProConta.Nucleo.Resultados;
using ProConta.UI.Base.Comandos;
using ProConta.UI.Base.Controles;

namespace ProConta.Facturacion.UI.VistaModelos;

/// <summary>
/// Plantillas desde la ficha del contrato (propietario 2026-12-10 10:12 y 10:17): editar y mover las cláusulas del tipo, cláusulas propias con el
/// mismo editor, pegar un contrato, secciones (crear, renombrar, mover y eliminar vacías) y tipos de contrato (nuevo, renombrar y eliminar).
/// Lo que cambia en el tipo es permanente; el contrato abierto conserva lo que se está escribiendo.
/// </summary>
public sealed partial class FichaContratoVM
{
    private ICommand? _nuevaSeccion, _pegar, _nuevoTipo, _renombrarTipo, _eliminarTipo;

    public ICommand NuevaSeccionCommand => _nuevaSeccion ??= new ComandoDelegado(() => _ = NuevaSeccionAsync(), () => _puedeEditar && _tipo is not null);
    public ICommand PegarContratoCommand => _pegar ??= new ComandoDelegado(() => PegarContrato(), () => _puedeEditar && _tipo is not null);
    public ICommand NuevoTipoCommand => _nuevoTipo ??= new ComandoDelegado(() => _ = NuevoTipoAsync(), () => _puedeEditar);
    public ICommand RenombrarTipoCommand => _renombrarTipo ??= new ComandoDelegado(() => _ = RenombrarTipoAsync(), () => _puedeEditar && _tipo is not null);
    public ICommand EliminarTipoCommand => _eliminarTipo ??= new ComandoDelegado(() => _ = EliminarTipoAsync(), () => _puedeEditar && _tipo is not null);

    private IReadOnlyList<BloqueContrato> SeccionesDelTipo => _biblioteca is null || _tipo is null ? [] : _biblioteca.Secciones(_tipo.Id);

    private IReadOnlyList<IReadOnlyList<SegmentoContrato>> Previa(string texto) =>
        _biblioteca is null || _datos is null ? [] : ComposicionContrato.Previa(texto, Construir(), _biblioteca, _datos);

    /// <summary>Vuelve a leer tipos, secciones y cláusulas y repinta la ficha sin perder lo escrito.</summary>
    private async Task RefrescarBibliotecaAsync(int? idTipo = null)
    {
        var cambios = _tieneCambios;
        var c = Construir();
        _biblioteca = await _servicio.BibliotecaAsync();
        Tipos = _biblioteca.Tipos;
        Avisar(nameof(Tipos));
        if (idTipo is int t && _biblioteca.Tipo(t) is { } nuevo && t != c.IdTipoContrato)
        {
            c.AplicarTipo(nuevo, ServicioContratos.FormaPorDefecto(_formas, nuevo.ClaseFormaPago));
            cambios = true;
        }
        await Mostrar(c);
        _tieneCambios = cambios;
        Avisar(nameof(TieneCambios), nameof(Ayuda));
    }

    private bool Comprobar(Resultado r, string titulo)
    {
        if (r.EsCorrecto) return true;
        _modulo.Dialogos.MostrarErrores(titulo, r.Errores);
        return false;
    }

    // ---------- cláusulas del tipo ----------

    internal void EditarClausula(ClausulaContratoVM vm) => _ = EditarClausulaAsync(vm.Clausula, null);

    internal void AnadirClausulaTipo(BloqueContratoVM b) => _ = EditarClausulaAsync(null, b.Bloque);

    private async Task EditarClausulaAsync(ClausulaBiblioteca? cl, BloqueContrato? seccion)
    {
        if (_tipo is null) return;
        var secciones = SeccionesDelTipo;
        var editor = new EditorClausulaVM(cl is null ? $"Cláusula nueva del tipo «{_tipo.Nombre}»" : $"Cambiar la cláusula «{cl.Nombre}»", _tipo.Nombre, false, secciones,
            secciones.FirstOrDefault(s => s.Id == (cl?.IdBloque ?? seccion?.Id)), cl, null, null, Previa, cl is not null);
        if (!_modulo.Dialogos.EditarClausula(editor)) return;
        if (editor.Quitar && cl is not null)
        {
            if (!Comprobar(await _servicio.QuitarClausulaAsync(cl.Id), "No he quitado la cláusula")) return;
            _modulo.Avisar($"He quitado «{cl.Nombre}» del tipo «{_tipo.Nombre}». Los contratos ya generados no cambian.");
        }
        else
        {
            if (!Comprobar(await _servicio.GuardarClausulaAsync(editor.Resultado()), "No he guardado la cláusula")) return;
            _modulo.Avisar($"Cláusula guardada en el tipo «{_tipo.Nombre}»: la recogen los contratos en borrador; los ya generados no cambian.");
        }
        await RefrescarBibliotecaAsync();
    }

    internal async void MoverClausula(ClausulaContratoVM vm, int sentido)
    {
        if (!Comprobar(await _servicio.MoverClausulaAsync(vm.Clausula.Id, sentido), "No he movido la cláusula")) return;
        await RefrescarBibliotecaAsync();
    }

    // ---------- cláusulas propias ----------

    internal void AnadirPropia(BloqueContratoVM b) => AbrirEditorPropia(null, b, "", "", "Cláusula propia de este contrato");

    internal void EditarPropia(ClausulaPropiaVM p) =>
        AbrirEditorPropia(p, Bloques.FirstOrDefault(b => b.Propias.Contains(p)), p.Nombre, p.Texto, $"Cambiar la cláusula propia «{p.Nombre}»");

    private void PegarContrato() =>
        AbrirEditorPropia(null, Bloques.LastOrDefault(b => b.EsNumerada), "", "", "Pegar un contrato: los párrafos sin numerar son secciones y los numerados, cláusulas");

    private async void AbrirEditorPropia(ClausulaPropiaVM? propia, BloqueContratoVM? b, string nombre, string texto, string titulo)
    {
        if (_tipo is null) return;
        var secciones = SeccionesDelTipo;
        var editor = new EditorClausulaVM(titulo, _tipo.Nombre, true, secciones, b?.Bloque, null, nombre, texto, Previa, false);
        if (!_modulo.Dialogos.EditarClausula(editor)) return;

        // Varios párrafos numerados: propone repartirlos en secciones y cláusulas.
        var analisis = PegadoContrato.Analizar(editor.Texto, secciones, editor.Seccion);
        if (analisis.Clausulas > 1 && propia is null)
        {
            var detalle = analisis.Secciones.Select(s => $"{s.Titulo}{(s.EsNueva ? " (sección nueva)" : "")}: {s.Clausulas.Count} cláusula{(s.Clausulas.Count == 1 ? "" : "s")}").ToList();
            var o = _modulo.Dialogos.Preguntar("Pegar un contrato", $"El texto tiene {analisis.Clausulas} cláusulas numeradas en {analisis.Secciones.Count} secciones.",
                [.. detalle, editor.TambienEnTipo
                    ? $"Se crean las {analisis.SeccionesNuevas} secciones nuevas y las cláusulas se añaden al tipo «{_tipo.Nombre}» como fijas, sin la numeración."
                    : $"Se crean las {analisis.SeccionesNuevas} secciones nuevas en el tipo y las cláusulas quedan como propias de este contrato, sin la numeración."],
                new OpcionMensaje("Repartir en secciones", "Crea las secciones que falten y una cláusula por párrafo numerado", Principal: true),
                new OpcionMensaje("Una sola cláusula", "Guarda todo el texto como una única cláusula propia"),
                new OpcionMensaje("Cancelar", "No cambia nada", Cancelar: true));
            if (o == 2 || o < 0) return;
            if (o == 0)
            {
                var r = await _servicio.AplicarPegadoAsync(_tipo.Id, analisis, editor.TambienEnTipo);
                if (!r.EsCorrecto) { _modulo.Dialogos.MostrarErrores("No he podido repartir el contrato", r.Errores); return; }
                var nuevas = r.Valor;
                await RefrescarBibliotecaAsync();
                foreach (var p in nuevas)
                    Bloques.FirstOrDefault(x => x.Bloque.Id == p.IdBloque)?.Propias.Add(new ClausulaPropiaVM(this, p.IdBloque, p.Nombre, p.Texto));
                if (nuevas.Count > 0) Cambiado();
                _modulo.Avisar(editor.TambienEnTipo
                    ? $"He añadido {analisis.Clausulas} cláusulas al tipo «{_tipo.Nombre}» ({analisis.SeccionesNuevas} secciones nuevas)."
                    : $"He añadido {analisis.Clausulas} cláusulas propias ({analisis.SeccionesNuevas} secciones nuevas en el tipo). Guarda el contrato para conservarlas.");
                return;
            }
        }

        var seccion = editor.Seccion!;
        var nombreFinal = editor.Nombre.Trim().Length > 0 ? editor.Nombre.Trim() : ServicioContratos.NombreDe(editor.Texto);
        if (editor.TambienEnTipo)
        {
            var r = await _servicio.GuardarClausulaAsync(editor.Resultado() with { Nombre = nombreFinal });
            if (!Comprobar(r, "No he guardado la cláusula en el tipo")) return;
            if (propia is not null) QuitarPropia(propia);
            await RefrescarBibliotecaAsync();
            _modulo.Avisar($"La cláusula está ahora en el tipo «{_tipo.Nombre}» y sale en este contrato como cláusula del tipo.");
            return;
        }
        if (propia is null)
        {
            Bloques.First(x => x.Bloque.Id == seccion.Id).Propias.Add(new ClausulaPropiaVM(this, seccion.Id, nombreFinal, editor.Texto.Trim()));
        }
        else
        {
            var actual = Bloques.FirstOrDefault(x => x.Propias.Contains(propia));
            if (actual is not null && actual.Bloque.Id != seccion.Id)
            {
                actual.Propias.Remove(propia);
                Bloques.First(x => x.Bloque.Id == seccion.Id).Propias.Add(propia);
                propia.IdBloque = seccion.Id;
            }
            propia.Nombre = nombreFinal;
            propia.Texto = editor.Texto.Trim();
        }
        Cambiado();
    }

    // ---------- secciones ----------

    private async Task NuevaSeccionAsync()
    {
        if (_tipo is null) return;
        var titulo = _modulo.Dialogos.PedirTexto("Sección nueva", $"Sección nueva del tipo «{_tipo.Nombre}». Sale al final, con su ordinal, cuando tenga alguna cláusula; muévela con las flechas.",
            "Título", "", "Crear la sección", 120);
        if (titulo is null) return;
        if (!Comprobar(await _servicio.CrearSeccionAsync(_tipo.Id, titulo), "No he creado la sección")) return;
        await RefrescarBibliotecaAsync();
        Pestana = 1;
    }

    internal async void RenombrarSeccion(BloqueContratoVM b)
    {
        var titulo = _modulo.Dialogos.PedirTexto("Renombrar la sección", $"Título de la sección en el documento (tipo «{_tipo?.Nombre}»).", "Título", b.Titulo, "Renombrar", 120);
        if (titulo is null || titulo.Trim() == b.Titulo) return;
        if (!Comprobar(await _servicio.RenombrarSeccionAsync(b.Bloque.Id, titulo), "No he renombrado la sección")) return;
        await RefrescarBibliotecaAsync();
    }

    internal async void MoverSeccion(BloqueContratoVM b, int sentido)
    {
        if (!Comprobar(await _servicio.MoverSeccionAsync(b.Bloque.Id, sentido), "No he movido la sección")) return;
        await RefrescarBibliotecaAsync();
    }

    internal async void EliminarSeccion(BloqueContratoVM b)
    {
        if (b.Propias.Count > 0)
        {
            _modulo.Dialogos.Preguntar("Eliminar la sección", $"«{b.Titulo}» tiene cláusulas propias de este contrato.", ["Quítalas o muévelas a otra sección con el lápiz y vuelve a intentarlo."], AvisoErrores.Entendido);
            return;
        }
        var o = _modulo.Dialogos.Preguntar("Eliminar la sección", $"¿Elimino la sección «{b.Titulo}» del tipo «{_tipo?.Nombre}»?",
            ["Solo se elimina si está vacía. Es un cambio del tipo: deja de existir para todos sus contratos."],
            new OpcionMensaje("Eliminar", "Elimina la sección vacía", Peligro: true), new OpcionMensaje("Cancelar", "No la elimina", Cancelar: true));
        if (o != 0) return;
        if (!Comprobar(await _servicio.EliminarSeccionAsync(b.Bloque.Id), "No he eliminado la sección")) return;
        await RefrescarBibliotecaAsync();
    }

    // ---------- tipos ----------

    private async Task NuevoTipoAsync()
    {
        if (_biblioteca is null) return;
        var eleccion = _modulo.Dialogos.PedirTipoNuevo(_biblioteca.Tipos, _tipo);
        if (eleccion is not { } e) return;
        var r = await _servicio.CrearTipoAsync(e.Nombre, e.IdBase);
        if (!Comprobar(r, "No he creado el tipo de contrato")) return;
        if (_original.EsNuevo) await RefrescarBibliotecaAsync(r.Valor);
        else await RefrescarBibliotecaAsync();
        _modulo.Avisar(_original.EsNuevo
            ? $"Tipo «{e.Nombre.Trim()}» creado y elegido para este contrato nuevo. Cambia sus cláusulas en la pestaña Cláusulas."
            : $"Tipo «{e.Nombre.Trim()}» creado. Elígelo en un contrato nuevo para usarlo.");
    }

    private async Task RenombrarTipoAsync()
    {
        if (_tipo is null) return;
        var nombre = _modulo.Dialogos.PedirTexto("Renombrar el tipo de contrato", "Nombre con que se elige el tipo (el título del documento no cambia).", "Nombre", _tipo.Nombre, "Renombrar", 60);
        if (nombre is null || nombre.Trim() == _tipo.Nombre) return;
        if (!Comprobar(await _servicio.RenombrarTipoAsync(_tipo.Id, nombre), "No he renombrado el tipo")) return;
        await RefrescarBibliotecaAsync();
    }

    private async Task EliminarTipoAsync()
    {
        if (_tipo is null || _biblioteca is null) return;
        var o = _modulo.Dialogos.Preguntar("Eliminar el tipo de contrato", $"¿Elimino el tipo «{_tipo.Nombre}» con todas sus secciones y cláusulas?",
            ["Solo se puede si no tiene ningún contrato guardado. No se puede deshacer."],
            new OpcionMensaje("Eliminar el tipo", "Lo elimina con sus secciones y cláusulas", Peligro: true), new OpcionMensaje("Cancelar", "No lo elimina", Cancelar: true));
        if (o != 0) return;
        var eliminado = _tipo;
        if (!Comprobar(await _servicio.EliminarTipoAsync(eliminado.Id), "No he eliminado el tipo")) return;
        var otro = _biblioteca.Tipos.First(t => t.Id != eliminado.Id);
        await RefrescarBibliotecaAsync(otro.Id);
        _modulo.Avisar($"Tipo «{eliminado.Nombre}» eliminado; este contrato nuevo pasa a «{otro.Nombre}».");
    }
}
