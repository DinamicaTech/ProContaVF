using System.Windows;
using System.Windows.Controls;
using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Resultados;
using ProConta.Terceros.Busqueda;
using ProConta.UI.Base.Atajos;
using ProConta.UI.Base.Contenedor;
using ProConta.UI.Base.Controles;

namespace ProConta.Tareas.UI;

/// <summary>Contexto de las tareas y lo que abre fuera de ellas (lo conecta el contenedor).</summary>
public sealed record ContextoTareas(ServicioTareas Servicio, string IdSociedad, string RazonSocial, Action<string> Avisar)
{
    /// <summary>Abre la ficha del registro vinculado.</summary>
    public Action<VinculoTarea>? AbrirVinculo { get; init; }

    /// <summary>Ventana «Buscar tercero».</summary>
    public ISelectorTerceros? Terceros { get; init; }

    /// <summary>Elige un documento del gestor documental, o añade uno; null si se cancela.</summary>
    public Func<Task<DocumentoElegido?>>? ElegirDocumento { get; init; }

    public Func<int, Task>? AbrirDocumento { get; init; }

    /// <summary>Las tareas han cambiado: lo usa Inicio para refrescar su agenda.</summary>
    public Action? Cambiado { get; init; }
}

/// <summary>Documento elegido para una tarea.</summary>
public sealed record DocumentoElegido(int Id, string Titulo);

/// <summary>Diálogos de las tareas (en pruebas se sustituyen por respuestas fijas).</summary>
public interface IDialogosTareas : IDialogosBase
{
    /// <summary>La ventana de alta y edición; true si se ha guardado.</summary>
    bool Editar(EdicionTareaVM edicion);

    /// <summary>Pide la nueva fecha al aplazar; null si se cancela.</summary>
    DateTime? PedirFecha(string explicacion, DateTime propuesta, DateTime minima);
}

/// <summary>
/// Tareas y recordatorios dentro del contenedor (docs/tareas.md): la pestaña Tareas (una sola), el apartado «Tareas» de las fichas y lo que se puede
/// hacer con una tarea desde la agenda de Inicio. Todos comparten las mismas acciones y el mismo «Deshacer».
/// </summary>
public sealed class ModuloTareas(ContextoTareas contexto, IAnfitrionPestanas anfitrion, IDialogosTareas dialogos)
{
    private PantallaTareasVM? _pantalla;
    private readonly List<WeakReference<ListaTareasVM>> _paneles = [];
    private CambioTareas? _ultimo;

    internal ContextoTareas Contexto => contexto;

    /// <summary>Qué ha hecho el último cambio; se enseña en las listas con su «Deshacer». Vacío si no hay ninguno.</summary>
    internal string TextoUltimo { get; private set; } = "";
    internal bool PuedeDeshacer => _ultimo is not null;

    /// <summary>Abre (o activa) la pantalla Tareas; con <paramref name="enfocar"/>, sin filtros y con esa tarea seleccionada.</summary>
    public void Abrir(int? enfocar = null)
    {
        if (_pantalla is null)
        {
            _pantalla = new PantallaTareasVM(this);
            anfitrion.Abrir(_pantalla);
        }
        else anfitrion.Activar(_pantalla);
        if (enfocar is int id) _pantalla.Enfocar(id);
        _ = _pantalla.CargarAsync();
    }

    internal void PantallaCerrada() => _pantalla = null;

    /// <summary>Apartado «Tareas» de una ficha; las nuevas nacen vinculadas a ella. Se carga al crearlo, para que la pestaña lleve su número.</summary>
    public (FrameworkElement Vista, ListaTareasVM Modelo) CrearPanel(VinculoTarea ficha)
    {
        var vm = new ListaTareasVM(this, ficha);
        _paneles.RemoveAll(w => !w.TryGetTarget(out _));
        _paneles.Add(new WeakReference<ListaTareasVM>(vm));
        _ = vm.CargarAsync();
        return (new Vistas.VistaPanelTareas { DataContext = vm }, vm);
    }

    /// <summary>Vuelve a leer la pantalla, los apartados abiertos y la agenda de Inicio.</summary>
    internal async Task RefrescarAsync()
    {
        var listas = new List<ListaTareasVM>();
        if (_pantalla is not null) listas.Add(_pantalla);
        foreach (var w in _paneles)
            if (w.TryGetTarget(out var p)) listas.Add(p);
        contexto.Cambiado?.Invoke();
        foreach (var l in listas) await l.CargarAsync();
    }

    // ---------- acciones (las usan la pantalla, las fichas y la agenda de Inicio) ----------

    private DateTime Hoy => contexto.Servicio.Hoy;

    public Task NuevaAsync(VinculoTarea? ficha = null) => EditarAsync(new Tarea { IdSociedad = contexto.IdSociedad, DiasAviso = 30, Vinculo = ficha });

    public async Task EditarAsync(Tarea t)
    {
        try
        {
            var activos = await contexto.Servicio.ActivosAsync(contexto.IdSociedad, t.Vinculo is { Tipo: TipoVinculoTarea.Activo } v ? v.Id : null);
            var contratos = await contexto.Servicio.ContratosAsync(contexto.IdSociedad);
            var edicion = new EdicionTareaVM(contexto, t, activos, contratos, dialogos);
            if (!dialogos.Editar(edicion) || edicion.Resultado is not { } cambio) return;
            await HechoAsync(cambio, $"{(t.Id == 0 ? "Apuntada" : "Guardada")}: {edicion.Titulo.Trim()}.");
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { Fallo(ex, "No he podido abrir la tarea."); }
    }

    /// <summary>Abre para editar la tarea tal como está ahora en la base de datos (desde la agenda de Inicio).</summary>
    public async Task AbrirAsync(int id)
    {
        try
        {
            if (await contexto.Servicio.LeerAsync(id) is { } t) { await EditarAsync(t); return; }
            contexto.Avisar("Esa tarea ya no existe: la ha eliminado otro operador u otra pantalla.");
            await RefrescarAsync();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { Fallo(ex, "No he podido abrir la tarea."); }
    }

    public Task HechasAsync(IReadOnlyList<Tarea> tareas)
    {
        var l = Pendientes(tareas);
        return HacerAsync(l, () => contexto.Servicio.HechasAsync(l), c =>
            (l.Count == 1 ? $"Hecha: {l[0].Titulo}." : $"{l.Count} tareas hechas.") +
            c.Creadas.Count switch { 0 => "", 1 => $" La siguiente vence el {ReglasTareas.Fecha(c.Creadas[0].Vencimiento)}.", var n => $" Creadas las {n} siguientes." });
    }

    public Task PendientesAsync(IReadOnlyList<Tarea> tareas)
    {
        var l = tareas.Where(t => t.FechaHecha is not null).ToList();
        return HacerAsync(l, () => contexto.Servicio.PendientesAsync(l), c =>
            (l.Count == 1 ? $"Vuelve a estar pendiente: {l[0].Titulo}." : $"{l.Count} tareas vuelven a estar pendientes.") +
            (c.Antes.Count - l.Count) switch { 0 => "", 1 => " He quitado la siguiente, que se creó al hacerla.", var n => $" He quitado las {n} siguientes, que se crearon al hacerlas." });
    }

    public Task AplazarSemanaAsync(IReadOnlyList<Tarea> tareas) => AplazarAsync(tareas, t => ReglasTareas.AplazarUnaSemana(t, Hoy));
    public Task AplazarMesAsync(IReadOnlyList<Tarea> tareas) => AplazarAsync(tareas, t => ReglasTareas.AplazarUnMes(t, Hoy));

    public async Task AplazarFechaAsync(IReadOnlyList<Tarea> tareas)
    {
        var l = Pendientes(tareas);
        if (l.Count == 0) return;
        if (dialogos.PedirFecha(l.Count == 1 ? l[0].Titulo : $"{l.Count} tareas: todas pasan a la misma fecha.", ReglasTareas.AplazarUnaSemana(l[0], Hoy), Hoy) is { } f)
            await AplazarAsync(l, _ => f);
    }

    private Task AplazarAsync(IReadOnlyList<Tarea> tareas, Func<Tarea, DateTime> nueva)
    {
        var l = Pendientes(tareas);
        return HacerAsync(l, () => contexto.Servicio.AplazarAsync(l, nueva),
            _ => l.Count == 1 ? $"«{l[0].Titulo}» aplazada al {ReglasTareas.Fecha(nueva(l[0]))}." : $"{l.Count} tareas aplazadas.");
    }

    public async Task EliminarAsync(IReadOnlyList<Tarea> tareas)
    {
        if (tareas.Count == 0) return;
        var detalles = new List<string>();
        if (tareas.Any(t => t.SeRepite && t.FechaHecha is null))
            detalles.Add("Al eliminar una tarea que se repite ya no se crearán las siguientes. Si solo quieres quitar esta vez, márcala como hecha.");
        if (tareas.Any(t => t.IdDocumento is not null)) detalles.Add("El documento vinculado no se borra: sigue en Documentos.");
        var una = tareas.Count == 1;
        if (dialogos.Preguntar(una ? "Eliminar la tarea" : "Eliminar las tareas", una ? $"¿Eliminar «{tareas[0].Titulo}»?" : $"¿Eliminar las {tareas.Count} tareas seleccionadas?",
                detalles.Count > 0 ? detalles : null,
                new OpcionMensaje("Cancelar", "Cierra sin eliminar nada", Cancelar: true),
                new OpcionMensaje("Eliminar", "Elimina lo seleccionado; se puede deshacer justo después", Principal: true, Peligro: true)) != 1) return;
        await HacerAsync(tareas, () => contexto.Servicio.EliminarAsync(tareas), _ => una ? $"Eliminada: {tareas[0].Titulo}." : $"{tareas.Count} tareas eliminadas.");
    }

    internal async Task DeshacerAsync()
    {
        if (_ultimo is not { } cambio) return;
        _ultimo = null;
        await EjecutarAsync(() => contexto.Servicio.DeshacerAsync(cambio), _ => "Deshecho.", deshace: true);
    }

    internal void AbrirVinculo(Tarea t) { if (t.Vinculo is { } v) contexto.AbrirVinculo?.Invoke(v); }

    internal async Task AbrirDocumentoAsync(Tarea t)
    {
        if (t.IdDocumento is not int id || contexto.AbrirDocumento is not { } abrir) return;
        try { await abrir(id); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { Fallo(ex, "No he podido abrir el documento."); }
    }

    private static List<Tarea> Pendientes(IReadOnlyList<Tarea> tareas) => tareas.Where(t => t.FechaHecha is null).ToList();

    private Task HacerAsync(IReadOnlyList<Tarea> tareas, Func<Task<Resultado<CambioTareas>>> accion, Func<CambioTareas, string> texto) =>
        tareas.Count == 0 ? Task.CompletedTask : EjecutarAsync(accion, texto, deshace: false);

    private async Task EjecutarAsync(Func<Task<Resultado<CambioTareas>>> accion, Func<CambioTareas, string> texto, bool deshace)
    {
        try
        {
            var r = await accion();
            if (r.EsCorrecto) { await HechoAsync(deshace ? null : r.Valor, texto(r.Valor)); return; }
            dialogos.MostrarErrores(deshace ? "No se ha deshecho" : "No se ha cambiado nada", r.Errores);
            await RefrescarAsync();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { Fallo(ex, "No he podido guardar el cambio en las tareas."); }
    }

    private async Task HechoAsync(CambioTareas? cambio, string texto)
    {
        _ultimo = cambio;
        TextoUltimo = texto;
        contexto.Avisar(texto);
        await RefrescarAsync();
    }

    private void Fallo(Exception ex, string mensaje) => dialogos.MostrarErrores("Tareas",
        [ErrorDeExcepcion.Explicar(ex, "Tareas.Datos", mensaje, "Suele pasar si la base de datos no está disponible en este momento (red o disco).",
            "Espera un momento, pulsa Actualizar (F5) y repítelo.")]);

    // ---------- menú contextual ----------

    /// <summary>
    /// Menú de las tareas seleccionadas: solo lo que se les puede hacer a todas. Es el mismo en la pantalla, en las fichas y en la agenda de Inicio, que
    /// añade «Ver en Tareas»; una ficha no ofrece abrirse a sí misma.
    /// </summary>
    public ContextMenu? CrearMenu(IReadOnlyList<Tarea> l, bool enInicio = false, VinculoTarea? ficha = null)
    {
        if (l.Count == 0) return null;
        var m = new ContextMenu();
        var unica = l.Count == 1 ? l[0] : null;
        if (unica is null)
        {
            m.Items.Add(new MenuItem { Header = $"{l.Count} tareas seleccionadas", IsEnabled = false });
            m.Items.Add(new Separator());
        }
        if (l.All(t => t.FechaHecha is null))
        {
            Opcion("Marcar como hecha", "Tareas.Hecha", "Espacio", "La quita de las pendientes y de la agenda; si se repite, crea la siguiente", () => HechasAsync(l));
            m.Items.Add(new Separator());
            const string solo = " Solo se mueve esta vez: si se repite, la siguiente conserva su fecha de siempre";
            Opcion("Aplazar una semana", "Tareas.AplazarSemana", "", "Una semana desde su vencimiento, o desde hoy si ya ha pasado." + solo, () => AplazarSemanaAsync(l));
            Opcion("Aplazar un mes", "Tareas.AplazarMes", "", "Un mes desde su vencimiento, o desde hoy si ya ha pasado." + solo, () => AplazarMesAsync(l));
            Opcion("Aplazar a otra fecha…", "Tareas.AplazarFecha", "", "Elige la nueva fecha." + solo, () => AplazarFechaAsync(l));
            m.Items.Add(new Separator());
        }
        else if (l.All(t => t.FechaHecha is not null))
        {
            Opcion("Volver a pendiente", "Tareas.Pendiente", "", "La deja pendiente otra vez; si al hacerla se creó la siguiente y no la has tocado, la quita", () => PendientesAsync(l));
            m.Items.Add(new Separator());
        }
        if (unica is not null)
        {
            Opcion("Editar…", OperativasPlataforma.AbrirSeleccion, "", "Cambia la tarea, su fecha, el aviso, la repetición o el vínculo. También con doble clic", () => EditarAsync(unica));
            if (unica.Vinculo is { } v && v.Tipo != ficha?.Tipo)
                Opcion($"Abrir el {v.NombreTipo.ToLowerInvariant()}", "Tareas.AbrirVinculo", "", $"Abre la ficha de {v.Nombre}", () => { AbrirVinculo(unica); return Task.CompletedTask; });
            if (unica.IdDocumento is not null)
                Opcion("Abrir el documento", "Tareas.AbrirDocumento", "", $"Abre «{unica.TituloDocumento}» con el programa de Windows", () => AbrirDocumentoAsync(unica));
            if (enInicio) Opcion("Ver en Tareas", "", "", "Abre la pantalla Tareas con esta seleccionada", () => { Abrir(unica.Id); return Task.CompletedTask; });
            m.Items.Add(new Separator());
        }
        Opcion("Eliminar…", "Tareas.Eliminar", "Supr", "Elimina lo seleccionado; pide confirmación", () => EliminarAsync(l));
        return m;

        // La tecla solo se enseña donde funciona: en las tablas de tareas, no en la agenda de Inicio.
        void Opcion(string texto, string operativa, string fija, string ayuda, Func<Task> accion)
        {
            var tecla = enInicio ? "" : CatalogoAtajos.Actual.Tecla(operativa) is { Length: > 0 } t ? t : fija;
            var i = new MenuItem { Header = texto, ToolTip = ayuda, InputGestureText = tecla };
            i.Click += (_, _) => _ = accion();
            m.Items.Add(i);
        }
    }
}
