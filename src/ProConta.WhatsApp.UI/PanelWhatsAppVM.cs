using System.Collections.ObjectModel;
using System.Windows.Input;
using ProConta.Datos.Persistencia;
using ProConta.UI.Base.Comandos;
using ProConta.UI.Base.Controles;
using ProConta.UI.Base.Modelos;

namespace ProConta.WhatsApp.UI;

/// <summary>
/// Pestaña WhatsApp de la ficha del tercero (integraciones/whatsapp E2): sus mensajes en la sociedad de trabajo con el aspecto de WhatsApp, sus
/// móviles con la casilla marcada y los botones «Enviar WhatsApp…» y «Actualizar» (que además recoge los avisos de entregado y leído).
/// </summary>
public sealed class PanelWhatsAppVM : ModeloVista
{
    private readonly ModuloWhatsApp _modulo;
    private EstadoVista _estado = EstadoVista.Cargando;
    private string _mensajeEstado = "";
    private string _moviles = "";
    private string? _aviso;
    private bool _cargando;
    private int _carga;

    internal PanelWhatsAppVM(ModuloWhatsApp modulo, int idTercero, string nombre)
    {
        _modulo = modulo;
        IdTercero = idTercero;
        Nombre = nombre;
        EnviarCommand = new ComandoDelegado(() => _ = _modulo.EnviarAsync(IdTercero, Nombre, null), () => !_cargando);
        ActualizarCommand = new ComandoDelegado(() => _ = CargarAsync(conEstados: true), () => !_cargando);
        Redactor = new RedactorWhatsAppVM(modulo, () => _modulo.RefrescarAsync(IdTercero),
            () => _ = _modulo.EnviarAsync(IdTercero, Nombre, Redactor?.Movil));
    }

    /// <summary>La caja de texto libre: escribe al móvil desde el que el tercero mandó su último mensaje, mientras dure la ventana de 24 h.</summary>
    public RedactorWhatsAppVM Redactor { get; }

    public int IdTercero { get; }
    public string Nombre { get; }
    public ObservableCollection<object> Elementos { get; } = [];
    public EstadoVista Estado { get => _estado; private set => Fijar(ref _estado, value); }
    public string MensajeEstado { get => _mensajeEstado; private set => Fijar(ref _mensajeEstado, value); }
    public string TextoMoviles { get => _moviles; private set => Fijar(ref _moviles, value); }

    /// <summary>Aviso de la recogida de estados (por ejemplo, sin intermediario o sin permisos en AWS); null si ha ido bien.</summary>
    public string? Aviso { get => _aviso; private set { if (Fijar(ref _aviso, value)) Avisar(nameof(HayAviso)); } }
    public bool HayAviso => !string.IsNullOrWhiteSpace(_aviso);

    public ICommand EnviarCommand { get; }
    public ICommand ActualizarCommand { get; }

    /// <summary>Se ha vuelto a pintar la lista: la vista baja al último mensaje.</summary>
    public event EventHandler? Pintado;

    /// <summary>Lee los mensajes; con <paramref name="conEstados"/>, antes recoge del intermediario los avisos de entrega.</summary>
    public async Task CargarAsync(bool conEstados)
    {
        var carga = ++_carga;
        _cargando = true;
        if (Elementos.Count == 0) Estado = EstadoVista.Cargando;
        try
        {
            var servicio = _modulo.Contexto.Servicio;
            if (conEstados)
            {
                var r = await servicio.RecogerAsync(_modulo.Contexto.IdSociedad);
                Aviso = r.EsCorrecto ? null : r.Errores[0].Mensaje + (r.Errores[0].AccionCorrectora is { } a ? " " + a : "");
            }
            var moviles = await servicio.MovilesAsync(IdTercero);
            var mensajes = await servicio.MensajesDeTerceroAsync(_modulo.Contexto.IdSociedad, IdTercero);
            if (carga != _carga) return;
            // El aviso de la recogida solo importa si hay enviados cuya entrega o lectura aún no consta.
            if (!mensajes.Any(m => m.Enviado && m.Estado is EstadoMensajeWhatsApp.Enviado or EstadoMensajeWhatsApp.Entregado)) Aviso = null;
            TextoMoviles = moviles.Count == 0
                ? "Ningún móvil tiene la casilla WhatsApp: márcala en la pestaña Tercero si el titular ha aceptado recibir WhatsApp."
                : (moviles.Count == 1 ? "Móvil con WhatsApp: " : "Móviles con WhatsApp: ") + string.Join(", ", moviles.Select(m => m.Descripcion));
            Elementos.Clear();
            foreach (var e in HistorialWhatsApp.ConSeparadores(mensajes, DateTime.Today, _modulo.AbrirFichero)) Elementos.Add(e);
            var ultimo = mensajes.Where(m => !m.Enviado).MaxBy(m => m.Fecha);
            Redactor.Fijar(ultimo?.Movil, ultimo?.Fecha);
            if (conEstados && ultimo is not null) await servicio.MarcarVistosAsync(_modulo.Contexto.IdSociedad, ultimo.Movil);
            MensajeEstado = moviles.Count == 0
                ? "Todavía no hay mensajes. Para escribirle, marca la casilla WhatsApp de su móvil en la pestaña Tercero y pulsa «Enviar WhatsApp…»."
                : "Todavía no hay mensajes con este tercero. Pulsa «Enviar WhatsApp…» para mandarle una plantilla.";
            Estado = mensajes.Count == 0 ? EstadoVista.Vacio : EstadoVista.Contenido;
            Pintado?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex)
        {
            if (carga != _carga) return;
            MensajeEstado = ErrorDeExcepcion.Texto(ex, "No he podido leer los mensajes de WhatsApp.", "Ha fallado la lectura de la base de datos.",
                "Pulsa «Actualizar»; si sigue, copia este mensaje para consultarlo.");
            Estado = EstadoVista.Error;
        }
        finally
        {
            if (carga == _carga) _cargando = false;
            CommandManager.InvalidateRequerySuggested();
        }
    }

    internal static IReadOnlyList<object> ConSeparadores(IReadOnlyList<MensajeWhatsApp> mensajes, DateTime hoy) => HistorialWhatsApp.ConSeparadores(mensajes, hoy);

    internal static string TextoDia(DateTime dia, DateTime hoy) => HistorialWhatsApp.TextoDia(dia, hoy);
}
