using System.Windows.Input;
using ProConta.UI.Base.Comandos;
using ProConta.UI.Base.Modelos;

namespace ProConta.Documentos.UI;

/// <summary>
/// Panel Documentos de una ficha (documentos 2026-11-18, maqueta validada): los documentos vinculados a ese registro con sus otros vínculos;
/// «Añadir…» y soltar ficheros los archivan y vinculan a él directamente (si falta el tipo o la fecha, quedan en «Por clasificar» ya vinculados);
/// «Vincular uno archivado…» busca entre los ya archivados. Menú contextual sobre el documento: abrir, carpeta, vínculos, versión y desvincular.
/// Con <see cref="Tambien"/> (la ficha del contrato con su activo, generar-contratos-a-partir-de-pdf 2026-12-28) la lista junta los documentos
/// de los dos registros, la columna «De» dice de cuál es cada uno y lo que se añade o vincula queda vinculado a los dos.
/// </summary>
public sealed class PanelDocumentosVM : ModeloVista
{
    private readonly ModuloDocumentos _modulo;
    private readonly AccionesDocumentos _acciones;
    private IReadOnlyList<FilaDocumentoVM> _filas = [];
    private FilaDocumentoVM? _actual;
    private bool _ocupado;
    private string _mensaje = "";

    internal PanelDocumentosVM(ModuloDocumentos modulo, Vinculo destino, Vinculo? tambien = null)
    {
        _modulo = modulo;
        _acciones = new AccionesDocumentos(modulo);
        Destino = destino;
        Tambien = tambien;
        AnadirCommand = new ComandoDelegado(() => _ = AnadirAsync(), () => !_ocupado);
        VincularArchivadoCommand = new ComandoDelegado(() => _ = VincularArchivadoAsync(), () => !_ocupado);
        AbrirCommand = new ComandoDelegado(p => _acciones.Abrir(Fila(p)), p => Fila(p) is not null);
        CarpetaCommand = new ComandoDelegado(p => _acciones.Carpeta(Fila(p)), p => Fila(p) is not null);
        CopiarRutaCommand = new ComandoDelegado(p => _acciones.CopiarRuta(Fila(p)), p => Fila(p) is not null);
        ClasificarCommand = new ComandoDelegado(p => { if (Fila(p) is { } f) _ = ClasificarAsync(f); }, p => Fila(p) is { Datos.PorClasificar: true });
        VincularCommand = new ComandoDelegado(p => { if (Fila(p) is { } f) _ = _acciones.VincularAsync([f], this).ContinueWith(_ => CargarAsync(), TaskScheduler.FromCurrentSynchronizationContext()); },
            p => Fila(p) is not null);
        NuevaVersionCommand = new ComandoDelegado(p => { if (Fila(p) is { } f) _ = _acciones.NuevaVersionAsync(f, this); }, p => Fila(p) is { Datos.PorClasificar: false });
        DesvincularCommand = new ComandoDelegado(p => { if (Fila(p) is { } f) _ = DesvincularAsync(f); }, p => Fila(p) is not null);
        VerEnDocumentosCommand = new ComandoDelegado(p => { if (Fila(p) is { } f) _modulo.AbrirDocumento(f.Id, f.Datos.PorClasificar); }, p => Fila(p) is not null);
        RefrescarCommand = new ComandoDelegado(() => _ = CargarAsync());
        // Siempre activos (propietario 2026-12-31 12:13): si no se puede, el mensaje dice por qué y cómo arreglarlo.
        EnviarCorreoCommand = new ComandoDelegado(p => _ = _acciones.EnviarAsync(Fila(p) is { } f ? [f] : [], porWhatsApp: false, Destino));
        EnviarWhatsAppCommand = new ComandoDelegado(p => _ = _acciones.EnviarAsync(Fila(p) is { } f ? [f] : [], porWhatsApp: true, Destino));
    }

    public Vinculo Destino { get; }
    /// <summary>Segundo registro cuyos documentos se ven también aquí (el activo del contrato); null en las demás fichas.</summary>
    public Vinculo? Tambien { get; }
    public bool ConTambien => Tambien is not null;
    private IReadOnlyList<Vinculo> Destinos => Tambien is null ? [Destino] : [Destino, Tambien];
    private string Etiquetas => Tambien is null ? Destino.Etiqueta : $"{Destino.Etiqueta} y {Tambien.Etiqueta}";
    public string Titulo => Tambien is null ? $"Documentos de {Destino.Etiqueta}" : $"Documentos de {Destino.Etiqueta} y de su {TiposEntidad.Nombre(Tambien.TipoEntidad).ToLowerInvariant()}";
    public string TextoSoltar => $"Suelta aquí ficheros: se archivan y quedan vinculados a {Etiquetas}";

    public ICommand AnadirCommand { get; }
    public ICommand VincularArchivadoCommand { get; }
    public ICommand AbrirCommand { get; }
    public ICommand CarpetaCommand { get; }
    public ICommand CopiarRutaCommand { get; }
    public ICommand ClasificarCommand { get; }
    public ICommand VincularCommand { get; }
    public ICommand NuevaVersionCommand { get; }
    public ICommand DesvincularCommand { get; }
    public ICommand VerEnDocumentosCommand { get; }
    public ICommand RefrescarCommand { get; }
    public ICommand EnviarCorreoCommand { get; }
    public ICommand EnviarWhatsAppCommand { get; }

    public bool Cargado { get; private set; }
    public IReadOnlyList<FilaDocumentoVM> Filas { get => _filas; private set { _filas = value; Avisar(nameof(Filas), nameof(SinDocumentos), nameof(Recuento)); } }
    public FilaDocumentoVM? Actual { get => _actual; set => Fijar(ref _actual, value); }
    public bool SinDocumentos => Cargado && _filas.Count == 0;
    public string Recuento => ModuloDocumentos.Plural(_filas.Count, "documento", "documentos");
    public string Mensaje { get => _mensaje; private set => Fijar(ref _mensaje, value); }
    public bool Ocupado { get => _ocupado; private set { if (Fijar(ref _ocupado, value)) CommandManager.InvalidateRequerySuggested(); } }

    private FilaDocumentoVM? Fila(object? p) => p as FilaDocumentoVM ?? _actual;

    public async Task CargarAsync()
    {
        try
        {
            var docs = (await _modulo.Contexto.Servicio.DeAsync(_modulo.Contexto.IdSociedad, Destino)).ToList();
            if (Tambien is not null)
                docs.AddRange((await _modulo.Contexto.Servicio.DeAsync(_modulo.Contexto.IdSociedad, Tambien)).Where(d => docs.All(x => x.IdDocumento != d.IdDocumento)));
            Cargado = true;
            Filas = docs.Select(d => new FilaDocumentoVM(d, () => { }) { Excluir = Destino, ExcluirTambien = Tambien }).ToList();
            Mensaje = "";
        }
        catch (Exception ex)
        {
            Cargado = true;
            Filas = [];
            Mensaje = ProConta.Datos.Persistencia.ErrorDeExcepcion.Texto(ex, "No he podido leer los documentos.", "Suele pasar si la base de datos no está disponible en este momento (red o disco).",
                "Cierra y vuelve a abrir la ficha para intentarlo de nuevo.");
        }
    }

    /// <summary>Ficheros soltados en el panel o elegidos con «Añadir…».</summary>
    public async Task SoltarAsync(IReadOnlyList<string> rutas)
    {
        if (rutas.Count == 0 || Ocupado) return;
        Ocupado = true;
        try { await _modulo.AnadirAsync(rutas, mover: false, Destino, Tambien); }
        finally { Ocupado = false; }
        await CargarAsync();
    }

    private async Task AnadirAsync()
    {
        if (_modulo.Dialogos.ElegirFicheros($"Añadir documentos a {Etiquetas}", varios: true) is { Count: > 0 } rutas) await SoltarAsync(rutas);
    }

    /// <summary>Busca entre los documentos archivados y vincula los elegidos a este registro.</summary>
    private async Task VincularArchivadoAsync()
    {
        if (!await _modulo.Contexto.Servicio.PuedeAsync()) { _modulo.SinPermiso(); return; }
        var archivados = await _modulo.Contexto.Servicio.ListarAsync(_modulo.Contexto.IdSociedad, EstadosDocumento.Archivado);
        var libres = archivados.Where(d => !Destinos.All(t => d.Vinculos.Any(v => v.MismoDestino(t)))).ToList();
        if (libres.Count == 0)
        {
            _modulo.Dialogos.Error("No hay documentos que vincular", "Todos los documentos archivados ya están vinculados aquí, o aún no hay ninguno. Usa «Añadir…» para subir uno nuevo.");
            return;
        }
        var elegido = _modulo.Dialogos.ElegirDocumentos($"Vincular a {Etiquetas}", "Busca por título, tipo o vínculo y marca los que quieras vincular aquí. Siguen también en sus otros vínculos.", libres);
        if (elegido is not { Count: > 0 }) return;
        var r = await _modulo.Contexto.Servicio.VincularAsync(elegido, Destinos, reemplazar: false);
        if (!r.EsCorrecto) { _modulo.Dialogos.MostrarErrores("No se ha vinculado", [r.Error!]); return; }
        _modulo.Contexto.Avisar($"{ModuloDocumentos.Plural(elegido.Count, "documento vinculado", "documentos vinculados")} a {Etiquetas}.");
        _modulo.Cambiado(this);
        await CargarAsync();
    }

    private async Task ClasificarAsync(FilaDocumentoVM f)
    {
        await _acciones.ClasificarAsync(f, this);
        await CargarAsync();
    }

    /// <summary>Doble clic: los pendientes se clasifican; los archivados se abren.</summary>
    public void AbrirOClasificar(FilaDocumentoVM f)
    {
        if (f.Datos.PorClasificar) _ = ClasificarAsync(f);
        else _acciones.Abrir(f);
    }

    private async Task DesvincularAsync(FilaDocumentoVM f)
    {
        // Desvincula del registro de la ficha; un documento que solo está aquí por el activo se desvincula del activo.
        var vinculo = f.Datos.Vinculos.FirstOrDefault(v => v.MismoDestino(Destino)) ?? f.Datos.Vinculos.FirstOrDefault(v => Tambien is not null && v.MismoDestino(Tambien));
        if (vinculo is not null && await _acciones.DesvincularAsync(f, vinculo, this)) await CargarAsync();
    }
}
