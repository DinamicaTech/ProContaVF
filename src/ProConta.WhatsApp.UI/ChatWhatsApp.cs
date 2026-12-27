using System.Globalization;
using System.Windows.Input;
using System.Windows.Threading;
using ProConta.UI.Base.Comandos;
using ProConta.UI.Base.Modelos;

namespace ProConta.WhatsApp.UI;

/// <summary>Separador de día entre burbujas («Hoy», «Ayer», «Lunes», «12/11/2026»), como en WhatsApp.</summary>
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

    /// <summary>Abre el fichero adjunto de un mensaje recibido (null si no tiene).</summary>
    public ICommand? AbrirFicheroCommand { get; init; }
    public bool TieneFichero => AbrirFicheroCommand is not null && (!string.IsNullOrWhiteSpace(Mensaje.Fichero) || Mensaje.IdDocumento is not null);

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
                       (Mensaje.Operador is { Length: > 0 } o && Enviado ? $" por {o}" : "") +
                       (!Enviado && Mensaje.NombrePerfil is { Length: > 0 } np ? $" ({np} en su perfil de WhatsApp)" : "") + ".");
            if (Mensaje.Plantilla is { Length: > 0 } p) partes.Add($"Plantilla {p} ({PlantillaWhatsApp.TextoIdioma(Mensaje.Idioma ?? "")}).");
            if (TieneFichero) partes.Add(Mensaje.Enviado ? "Pulsa «Abrir» para ver el documento enviado (del gestor documental)." : "Pulsa «Abrir» para ver el fichero que ha mandado.");
            if (Mensaje.Error is { Length: > 0 } e) partes.Add(e);
            return string.Join("\n", partes);
        }
    }
}

/// <summary>Las burbujas de un historial con los separadores de día.</summary>
public static class HistorialWhatsApp
{
    public static IReadOnlyList<object> ConSeparadores(IReadOnlyList<MensajeWhatsApp> mensajes, DateTime hoy, Action<MensajeWhatsApp>? abrirFichero = null)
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
            lista.Add(new BurbujaVM(m)
            {
                AbrirFicheroCommand = abrirFichero is not null && (!string.IsNullOrWhiteSpace(m.Fichero) || m.IdDocumento is not null) ? new ComandoDelegado(() => abrirFichero(m)) : null,
            });
        }
        return lista;
    }

    public static string TextoDia(DateTime dia, DateTime hoy)
    {
        var es = CultureInfo.GetCultureInfo("es-ES");
        if (dia == hoy.Date) return "Hoy";
        if (dia == hoy.Date.AddDays(-1)) return "Ayer";
        if (dia > hoy.Date.AddDays(-7) && dia < hoy.Date) { var n = es.DateTimeFormat.GetDayName(dia.DayOfWeek); return char.ToUpper(n[0], es) + n[1..]; }
        return dia.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
    }
}

/// <summary>
/// Caja para escribir texto libre a un móvil (integraciones/whatsapp E3), con la cuenta atrás de la ventana de 24 horas desde el último mensaje
/// del cliente. Cerrada la ventana, solo queda «Enviar plantilla…». Intro envía y Mayús+Intro salta de línea, como en WhatsApp.
/// </summary>
public sealed class RedactorWhatsAppVM : ModeloVista
{
    private readonly ModuloWhatsApp _modulo;
    private readonly Func<Task> _trasEnviar;
    private readonly DispatcherTimer? _reloj;
    private string? _movil;
    private DateTime? _ultimoRecibido;
    private string _texto = "";
    private bool _enviando;

    internal RedactorWhatsAppVM(ModuloWhatsApp modulo, Func<Task> trasEnviar, Action enviarPlantilla)
    {
        _modulo = modulo;
        _trasEnviar = trasEnviar;
        EnviarCommand = new ComandoDelegado(() => _ = EnviarAsync(), () => PuedeEnviar);
        EnviarPlantillaCommand = new ComandoDelegado(enviarPlantilla, () => _movil is not null && !_enviando);
        if (System.Windows.Application.Current?.Dispatcher is { } d && d.CheckAccess())
        {
            _reloj = new DispatcherTimer(TimeSpan.FromSeconds(30), DispatcherPriority.Background, (_, _) => AvisarVentana(), d);
            _reloj.Start();
        }
    }

    public string? Movil => _movil;
    public bool HayMovil => _movil is not null;
    public string Texto { get => _texto; set { if (Fijar(ref _texto, value ?? "")) Avisar(nameof(PuedeEnviar)); } }
    public bool VentanaAbierta => Ventana24h.Restante(_ultimoRecibido, _modulo.Contexto.Servicio.Ahora) is not null;
    public string TextoVentana => _movil is null ? "" : Ventana24h.Texto(_ultimoRecibido, _modulo.Contexto.Servicio.Ahora);
    public bool PuedeEnviar => !_enviando && _movil is not null && VentanaAbierta && _texto.Trim().Length > 0;
    public bool Enviando { get => _enviando; private set { if (Fijar(ref _enviando, value)) Avisar(nameof(PuedeEnviar)); } }

    public string AyudaEnviar => _movil is null ? "No hay a qué móvil escribir"
        : !VentanaAbierta ? TextoVentana
        : _texto.Trim().Length == 0 ? "Escribe el mensaje"
        : $"Envía el texto a +{_movil} (Intro)";

    public ICommand EnviarCommand { get; }
    public ICommand EnviarPlantillaCommand { get; }

    /// <summary>A qué móvil se escribe y cuándo escribió el cliente por última vez.</summary>
    public void Fijar(string? movil, DateTime? ultimoRecibido)
    {
        _movil = movil;
        _ultimoRecibido = ultimoRecibido;
        Avisar(nameof(Movil), nameof(HayMovil));
        AvisarVentana();
    }

    private void AvisarVentana() => Avisar(nameof(VentanaAbierta), nameof(TextoVentana), nameof(PuedeEnviar), nameof(AyudaEnviar));

    internal void Detener() => _reloj?.Stop();

    internal async Task EnviarAsync()
    {
        if (!PuedeEnviar || _movil is not { } movil) return;
        Enviando = true;
        try
        {
            var r = await _modulo.Contexto.Servicio.EnviarTextoAsync(_modulo.Contexto.IdSociedad, movil, _texto, _modulo.Contexto.Operador);
            var apuntado = r.EsCorrecto || r.Errores[0].Codigo is "WhatsApp.ErrorMeta" or "WhatsApp.SinConexion" or "WhatsApp.SinIdMensaje";
            if (r.EsCorrecto) Texto = "";
            if (apuntado) await _trasEnviar();
            if (!r.EsCorrecto)
                _modulo.Dialogos.MostrarErrores("No se ha enviado el WhatsApp", r.Errores, apuntado ? "Queda apuntado como fallido en la conversación." : null);
        }
        finally { Enviando = false; }
    }
}
