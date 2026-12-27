using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Input;
using ProConta.Datos.Persistencia;
using ProConta.UI.Base.Comandos;
using ProConta.UI.Base.Controles;
using ProConta.UI.Base.Modelos;

namespace ProConta.WhatsApp.UI;

/// <summary>Separador de día entre burbujas («Hoy», «Ayer», «lunes», «12/11/2026»), como en WhatsApp.</summary>
public sealed record SeparadorDiaVM(string Texto);

/// <summary>Una burbuja del historial: enviadas a la derecha en verde claro y recibidas a la izquierda en blanco, con la hora y las marcas.</summary>
public sealed class BurbujaVM(MensajeWhatsApp m)
{
    public MensajeWhatsApp Mensaje { get; } = m;
    public bool Enviado => Mensaje.Enviado;
    public string Texto => Mensaje.Texto;
    public string Hora => Mensaje.Fecha.ToString("HH:mm", CultureInfo.InvariantCulture);
    public bool Fallido => Mensaje.Estado == EstadoMensajeWhatsApp.Fallido;
    public bool Leido => Mensaje.Estado == EstadoMensajeWhatsApp.Leido;

    /// <summary>Un visto (enviado), dos (entregado o leído; azules si leído) o «!» si ha fallado; nada en los recibidos.</summary>
    public string Marca => !Enviado ? "" : Mensaje.Estado switch
    {
        EstadoMensajeWhatsApp.Enviado => "✓",
        EstadoMensajeWhatsApp.Entregado or EstadoMensajeWhatsApp.Leido => "✓✓",
        EstadoMensajeWhatsApp.Fallido => "!",
        _ => "",
    };

    public string? Etiqueta => Mensaje.Plantilla is { Length: > 0 } p ? $"Plantilla {p}" : null;

    public string Ayuda
    {
        get
        {
            var estado = Mensaje.Estado switch
            {
                EstadoMensajeWhatsApp.Enviado => "Enviado: Meta lo ha aceptado; aún no consta que haya llegado al móvil",
                EstadoMensajeWhatsApp.Entregado => "Entregado en el móvil del cliente",
                EstadoMensajeWhatsApp.Leido => "Leído por el cliente",
                EstadoMensajeWhatsApp.Fallido => "No se ha entregado",
                _ => "Recibido",
            };
            var partes = new List<string> { $"{estado}{(Mensaje.FechaEstado is { } f && Mensaje.Estado != EstadoMensajeWhatsApp.Enviado ? $" ({RepositorioWhatsApp.Fecha(f)})" : "")}." };
            partes.Add($"{(Enviado ? "Enviado" : "Recibido")} el {RepositorioWhatsApp.Fecha(Mensaje.Fecha)} {(Enviado ? "a" : "desde")} +{Mensaje.Movil}" +
                       (Mensaje.Operador is { Length: > 0 } o && Enviado ? $" por {o}" : "") + ".");
            if (Mensaje.Plantilla is { Length: > 0 } p) partes.Add($"Plantilla {p} ({PlantillaWhatsApp.TextoIdioma(Mensaje.Idioma ?? "")}).");
            if (Mensaje.Error is { Length: > 0 } e) partes.Add(e);
            return string.Join("\n", partes);
        }
    }
}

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
    }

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
                var r = await servicio.ActualizarEstadosAsync(_modulo.Contexto.IdSociedad);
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
            foreach (var e in ConSeparadores(mensajes, DateTime.Today)) Elementos.Add(e);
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

    /// <summary>Las burbujas con un separador delante de cada día.</summary>
    internal static IReadOnlyList<object> ConSeparadores(IReadOnlyList<MensajeWhatsApp> mensajes, DateTime hoy)
    {
        var lista = new List<object>();
        DateTime? dia = null;
        foreach (var m in mensajes.OrderBy(m => m.Fecha).ThenBy(m => m.Id))
        {
            if (dia != m.Fecha.Date)
            {
                dia = m.Fecha.Date;
                lista.Add(new SeparadorDiaVM(TextoDia(m.Fecha.Date, hoy)));
            }
            lista.Add(new BurbujaVM(m));
        }
        return lista;
    }

    internal static string TextoDia(DateTime dia, DateTime hoy)
    {
        var es = CultureInfo.GetCultureInfo("es-ES");
        if (dia == hoy.Date) return "Hoy";
        if (dia == hoy.Date.AddDays(-1)) return "Ayer";
        if (dia > hoy.Date.AddDays(-7) && dia < hoy.Date) { var n = es.DateTimeFormat.GetDayName(dia.DayOfWeek); return char.ToUpper(n[0], es) + n[1..]; }
        return dia.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
    }
}
