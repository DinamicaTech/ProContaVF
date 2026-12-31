using System.Windows;
using ProConta.UI.Base.Contenedor;
using ProConta.UI.Base.Controles;

namespace ProConta.Documentos.UI;

/// <summary>Contexto del gestor documental y lo que abre fuera de él (lo conecta el contenedor).</summary>
public sealed record ContextoDocumentos(ServicioDocumentos Servicio, string IdSociedad, string RazonSocial, Action<string> Avisar)
{
    /// <summary>Abre el registro de un vínculo (el modelo, el tercero, el activo, la factura, el asiento…); null si no se sabe abrir.</summary>
    public Func<Vinculo, bool>? AbrirDestino { get; init; }

    /// <summary>
    /// Lleva un PDF que resultó ser una factura de compra a Compras (lo copia a la carpeta de facturas recibidas del ejercicio y abre la pantalla).
    /// Devuelve null si ha ido bien o el error que hay que enseñar.
    /// </summary>
    public Func<string, Task<string?>>? EnviarACompras { get; init; }

    /// <summary>
    /// Después de añadir documentos al panel de un registro (el vínculo y los documentos añadidos): por ejemplo, registrar el justificante de la
    /// AEAT arrastrado a los documentos de un periodo de un modelo. Lo conecta el contenedor; null si no hay nada que hacer.
    /// </summary>
    public Func<Vinculo, IReadOnlyList<DocumentoListado>, Task>? TrasAnadir { get; init; }
}

/// <summary>
/// Documentos archivados para «Enviar por correo…» o «Enviar por WhatsApp…» (integraciones/whatsapp E7c): los elegidos y la ficha desde la que se
/// envían (el tercero, activo o contrato del panel), o null desde la pantalla Documentos.
/// </summary>
public sealed record EnvioDocumentos(IReadOnlyList<DocumentoListado> Documentos, Vinculo? Ficha);

/// <summary>Respuesta de <see cref="IDialogosDocumentos.ElegirUno"/>: el documento, o que se quiere añadir un fichero.</summary>
public sealed record EleccionDocumento(DocumentoListado? Documento, bool Anadir = false);

/// <summary>Diálogos del gestor documental (en pruebas se sustituyen por respuestas fijas).</summary>
public interface IDialogosDocumentos : IDialogosBase
{
    void Error(string titulo, string mensaje, IReadOnlyList<string>? detalles = null);

    /// <summary>Elige uno o varios ficheros; null si se cancela.</summary>
    IReadOnlyList<string>? ElegirFicheros(string titulo, bool varios);

    /// <summary>Elige una carpeta; null si se cancela.</summary>
    string? ElegirCarpeta(string titulo);

    /// <summary>El buscador «Vincular a…»; true si se acepta (lo elegido queda en <see cref="VincularVM.Elegidos"/>).</summary>
    bool Vincular(VincularVM vincular);

    /// <summary>Elige documentos archivados de una lista con buscador; devuelve sus Id o null si se cancela.</summary>
    IReadOnlyList<int>? ElegirDocumentos(string titulo, string explicacion, IReadOnlyList<DocumentoListado> documentos);

    /// <summary>
    /// Elige un solo documento de una lista con buscador; null si se cancela. Con <see cref="EleccionDocumento.Anadir"/>, quiere añadir un fichero nuevo.
    /// </summary>
    EleccionDocumento? ElegirUno(string titulo, string explicacion, IReadOnlyList<DocumentoListado> documentos);

    /// <summary>Elige un tipo de documento; null si se cancela.</summary>
    TipoDocumento? ElegirTipo(IReadOnlyList<TipoDocumento> tipos, string explicacion);

    /// <summary>Pide un texto (por ejemplo, el motivo de una versión); null si se cancela.</summary>
    string? PedirTexto(string titulo, string explicacion, string propuesto);

    /// <summary>
    /// «Clasificar y archivar…» de un documento pendiente: tipo, fecha y título; null si se cancela. Lo que ya tiene viene propuesto.
    /// </summary>
    (string Tipo, DateTime Fecha, string Titulo)? Clasificar(IReadOnlyList<TipoDocumento> tipos, string? tipo, DateTime? fecha, string titulo, string explicacion);

    /// <summary>Copia un texto al portapapeles; false si no se ha podido.</summary>
    bool Copiar(string texto);

    /// <summary>Abre un fichero con el programa del sistema.</summary>
    void AbrirFichero(string ruta);

    /// <summary>Abre el Explorador con el fichero seleccionado.</summary>
    void MostrarEnCarpeta(string ruta);
}

/// <summary>
/// Gestor documental dentro del contenedor (documentos 2026-11-18): la pestaña Documentos (una sola) y los paneles Documentos de las fichas.
/// </summary>
public sealed class ModuloDocumentos(ContextoDocumentos contexto, IAnfitrionPestanas anfitrion, IDialogosDocumentos dialogos)
{
    private PantallaDocumentosVM? _pantalla;
    private readonly List<WeakReference<PanelDocumentosVM>> _paneles = [];

    internal ContextoDocumentos Contexto => contexto;

    /// <summary>Abre el correo con los documentos adjuntos (lo pone el contenedor cuando ya hay correo); null, se explica que no está disponible.</summary>
    public Func<EnvioDocumentos, Task>? EnviarPorCorreo { get; set; }

    /// <summary>Abre el envío por WhatsApp de cada documento (lo pone el contenedor); null, se explica que no está disponible.</summary>
    public Func<EnvioDocumentos, Task>? EnviarPorWhatsApp { get; set; }
    internal IDialogosDocumentos Dialogos => dialogos;

    /// <summary>Abre (o activa) la pantalla Documentos; con <paramref name="bandeja"/>, en «Por clasificar».</summary>
    public void Abrir(bool bandeja = false) => Abrir(bandeja, null, null);

    private void Abrir(bool bandeja, int? enfocar, string? buscar)
    {
        if (_pantalla is null)
        {
            _pantalla = new PantallaDocumentosVM(this);
            anfitrion.Abrir(_pantalla);
        }
        else anfitrion.Activar(_pantalla);
        if (bandeja) _pantalla.VerBandeja = true;
        // El documento a enfocar se fija antes de cargar: la carga lo lee al empezar (antes se fijaba después y, con la pantalla ya abierta, se perdía).
        if (enfocar is int id) _pantalla.Enfocar(id, buscar);
        _ = _pantalla.CargarAsync();
    }

    /// <summary>Abre la pantalla con un documento a la vista (desde el panel de una ficha).</summary>
    public void AbrirDocumento(int idDocumento, bool porClasificar) => Abrir(porClasificar, idDocumento, null);

    /// <summary>
    /// Abre la pantalla con ese documento elegido y su título en el buscador, para que en la lista solo se vea él; borrando el buscador vuelve la lista
    /// entera (contabilidad/procesos/libro-de-actas 2026-12-14 «Ver en Documentos»).
    /// </summary>
    public void AbrirSoloDocumento(int idDocumento, bool porClasificar, string titulo) => Abrir(porClasificar, idDocumento, titulo);

    /// <summary>
    /// Elimina esos documentos con la misma confirmación que la pantalla Documentos (vínculos, justificantes de la AEAT, papelera de Windows);
    /// true si se han eliminado. Lo usa la tabla de actas de Legalización de libros.
    /// </summary>
    public async Task<bool> EliminarDocumentosAsync(IReadOnlyList<int> ids)
    {
        var filas = new List<FilaDocumentoVM>();
        foreach (var id in ids.Distinct())
            if (await contexto.Servicio.LeerAsync(id) is { } d) filas.Add(new FilaDocumentoVM(d, () => { }));
        if (filas.Count == 0)
        {
            dialogos.Error("No se ha eliminado", "Esos documentos ya no están en el gestor documental: puede que los haya eliminado otra pantalla. Pulsa Actualizar para ver la lista al día.");
            return false;
        }
        return await new AccionesDocumentos(this).EliminarAsync(filas, null);
    }

    internal void PantallaCerrada() => _pantalla = null;

    /// <summary>
    /// Elige un documento, archivado o por clasificar, o añade un fichero a «Por clasificar» y lo devuelve (lo usan las tareas, docs/tareas.md);
    /// null si se cancela o no se ha podido añadir.
    /// </summary>
    public async Task<DocumentoListado?> ElegirUnoAsync(string titulo, string explicacion)
    {
        var s = contexto.Servicio;
        var todos = (await s.ListarAsync(contexto.IdSociedad, EstadosDocumento.Archivado)).Concat(await s.ListarAsync(contexto.IdSociedad, EstadosDocumento.PorClasificar)).ToList();
        if (dialogos.ElegirUno(titulo, explicacion, todos) is not { } r) return null;
        if (!r.Anadir) return r.Documento;
        if (dialogos.ElegirFicheros("Añadir un fichero", varios: false) is not { Count: > 0 } rutas) return null;
        return await AnadirAsync(rutas, mover: false, null) is [var id, ..] ? await s.LeerAsync(id) : null;
    }

    /// <summary>Abre un documento con el programa de Windows; si ya no está, lo dice.</summary>
    public async Task AbrirFicheroAsync(int idDocumento)
    {
        if (await contexto.Servicio.LeerAsync(idDocumento) is { } d) new AccionesDocumentos(this).Abrir(new FilaDocumentoVM(d, () => { }));
        else dialogos.Error("El documento ya no está", "Se ha eliminado del gestor documental desde otra pantalla. Pulsa Actualizar para ver la lista al día.");
    }

    /// <summary>Panel Documentos para la ficha de un registro (un tercero, un activo, un modelo…). Se carga al enseñarse.</summary>
    public FrameworkElement CrearPanel(Vinculo destino, Vinculo? tambien = null)
    {
        var vm = new PanelDocumentosVM(this, destino, tambien);
        _paneles.Add(new WeakReference<PanelDocumentosVM>(vm));
        return new Vistas.VistaPanelDocumentos { DataContext = vm };
    }

    /// <summary>
    /// Panel Documentos y, aparte, la vista previa del documento que se elige en él (la ficha del contrato la pone en su panel derecho,
    /// generar-contratos-a-partir-de-pdf 2026-12-28).
    /// </summary>
    public (FrameworkElement Panel, FrameworkElement Previa) CrearPanelConPrevia(Vinculo destino, Vinculo? tambien = null)
    {
        var panel = CrearPanel(destino, tambien);
        var previa = new Vistas.VistaPrevia { AvisoVacio = "Elige un documento de la lista para verlo aquí." };
        System.Windows.Data.BindingOperations.SetBinding(previa, Vistas.VistaPrevia.RutaProperty,
            new System.Windows.Data.Binding("Actual.Ruta") { Source = panel.DataContext, Mode = System.Windows.Data.BindingMode.OneWay });
        return (panel, previa);
    }

    /// <summary>Lo llama cualquier parte tras cambiar documentos: la pantalla y los paneles abiertos vuelven a leer.</summary>
    internal void Cambiado(object? origen = null)
    {
        if (_pantalla is not null && !ReferenceEquals(origen, _pantalla)) _ = _pantalla.CargarAsync();
        _paneles.RemoveAll(w => !w.TryGetTarget(out _));
        foreach (var w in _paneles)
            if (w.TryGetTarget(out var p) && !ReferenceEquals(p, origen) && p.Cargado) _ = p.CargarAsync();
    }

    internal void SinPermiso() => dialogos.Error("Sin permiso para los documentos",
        "No tienes permiso para añadir, archivar, vincular ni eliminar documentos: la acción «Documentos» tiene grupos asignados y el tuyo no está entre ellos. " +
        "Puedes verlos y abrirlos. Pide el permiso a quien administra los permisos.");

    /// <summary>
    /// Añade ficheros: a la bandeja (pantalla) o, con <paramref name="destino"/>, vinculados a ese registro y archivados si la propuesta está completa
    /// (panel de una ficha). Avisa de lo añadido, lo repetido y los errores.
    /// </summary>
    internal async Task<IReadOnlyList<int>> AnadirAsync(IReadOnlyList<string> rutas, bool mover, Vinculo? destino, Vinculo? tambien = null)
    {
        if (rutas.Count == 0) return [];
        if (!await contexto.Servicio.PuedeAsync()) { SinPermiso(); return []; }
        var r = await contexto.Servicio.AnadirABandejaAsync(contexto.IdSociedad, rutas, mover, destino is null ? null : tambien is null ? [destino] : [destino, tambien], archivarSiListo: destino is not null);
        if (!r.EsCorrecto)
        {
            dialogos.MostrarErrores("No he podido añadir los documentos", r.Errores);
            return [];
        }
        var v = r.Valor;
        var detalles = v.Repetidos.Concat(v.Errores).ToList();
        if (v.Anadidos.Count > 0)
        {
            if (destino is null) contexto.Avisar($"{Plural(v.Anadidos.Count, "fichero añadido", "ficheros añadidos")} a «Por clasificar». Revisa las propuestas y archiva.");
            else
            {
                var docs = await contexto.Servicio.DeAsync(contexto.IdSociedad, destino);
                var pendientes = docs.Count(d => v.Anadidos.Contains(d.IdDocumento) && d.PorClasificar);
                contexto.Avisar(pendientes == 0
                    ? $"{Plural(v.Anadidos.Count, "documento archivado", "documentos archivados")} y vinculado{(v.Anadidos.Count == 1 ? "" : "s")} a {destino.Etiqueta}{(tambien is null ? "" : " y " + tambien.Etiqueta)}."
                    : $"Vinculado{(v.Anadidos.Count == 1 ? "" : "s")} a {destino.Etiqueta}{(tambien is null ? "" : " y " + tambien.Etiqueta)}. {Plural(pendientes, "queda", "quedan")} en Documentos › Por clasificar porque falta el tipo o la fecha.");
                if (contexto.TrasAnadir is { } tras)
                {
                    try { await tras(destino, [.. docs.Where(d => v.Anadidos.Contains(d.IdDocumento))]); }
                    catch (Exception ex) when (ex is not OutOfMemoryException) { contexto.Avisar(ProConta.Datos.Persistencia.ErrorDeExcepcion.Texto(ex, "Documentos añadidos, pero no he podido terminar de procesarlos (los justificantes de la AEAT no se han registrado).",
                        "Suele pasar si el PDF no se puede leer o la base de datos no estaba disponible en ese momento.", "Los documentos están guardados: ábrelos en Documentos y, si es un justificante, regístralo desde su pantalla.")); }
                }
            }
        }
        if (detalles.Count > 0)
            dialogos.Error(v.Anadidos.Count == 0 ? "No se ha añadido nada" : "Algunos ficheros no se han añadido",
                v.Anadidos.Count == 0 ? "Ninguno de los ficheros se ha añadido:" : $"Se han añadido {v.Anadidos.Count}; el resto, no:", detalles);
        Cambiado();
        return v.Anadidos;
    }

    internal static string Plural(int n, string uno, string varios) => n == 1 ? $"1 {uno}" : $"{n} {varios}";
}
