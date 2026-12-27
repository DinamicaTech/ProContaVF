using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Input;
using ProConta.Datos.Persistencia;
using ProConta.UI.Base.Comandos;
using ProConta.UI.Base.Contenedor;
using ProConta.UI.Base.Controles;
using ProConta.UI.Base.Modelos;

namespace ProConta.WhatsApp.UI;

/// <summary>Filtro de la lista de conversaciones.</summary>
public enum FiltroConversaciones { Todas, NoLeidas, SinAsignar }

/// <summary>Una fila de la lista de conversaciones: avatar con iniciales, nombre, último mensaje, hora y cuántos sin leer.</summary>
public sealed class FilaConversacionVM(ConversacionWhatsApp c, DateTime hoy)
{
    public ConversacionWhatsApp Conversacion { get; } = c;
    public string Movil => Conversacion.Movil;
    public string Nombre => Conversacion.Nombre;
    public string Iniciales
    {
        get
        {
            if (Conversacion.NombreTercero is null && Conversacion.DescripcionReserva is null && Conversacion.NombrePerfil is null) return "#";
            var partes = Nombre.Split([' ', '.', ','], StringSplitOptions.RemoveEmptyEntries).Where(p => char.IsLetter(p[0])).Take(2).ToList();
            return partes.Count == 0 ? "#" : string.Concat(partes.Select(p => char.ToUpper(p[0], CultureInfo.CurrentCulture)));
        }
    }

    /// <summary>El último mensaje en una línea (con las marcas si es nuestro).</summary>
    public string Resumen
    {
        get
        {
            var texto = Conversacion.UltimoTexto.ReplaceLineEndings(" ");
            if (!Conversacion.UltimoEnviado) return texto;
            var marca = Conversacion.UltimoEstado switch
            {
                EstadoMensajeWhatsApp.Fallido => "! ",
                EstadoMensajeWhatsApp.Entregado or EstadoMensajeWhatsApp.Leido => "✓✓ ",
                _ => "✓ ",
            };
            return marca + texto;
        }
    }

    public string Hora => Conversacion.UltimaFecha.Date == hoy.Date ? Conversacion.UltimaFecha.ToString("HH:mm", CultureInfo.InvariantCulture)
        : Conversacion.UltimaFecha.Date == hoy.Date.AddDays(-1) ? "Ayer"
        : Conversacion.UltimaFecha > hoy.Date.AddDays(-7) ? HistorialWhatsApp.TextoDia(Conversacion.UltimaFecha.Date, hoy)
        : Conversacion.UltimaFecha.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    public int NoVistos => Conversacion.NoVistos;
    public bool HayNoVistos => NoVistos > 0;
    public bool SinAsignar => Conversacion.SinAsignar;

    /// <summary>A quién está asignada, debajo del nombre en la cabecera del chat.</summary>
    public string Asignacion => Conversacion.IdTercero is not null ? $"Tercero · {ConversacionWhatsApp.MovilVisible(Movil)}"
        : Conversacion.DescripcionReserva is { } r ? $"Reserva {r} · {ConversacionWhatsApp.MovilVisible(Movil)}"
        : $"Sin asignar · {ConversacionWhatsApp.MovilVisible(Movil)}" + (Conversacion.NombrePerfil is { } p ? $" · «{p}» en WhatsApp" : "");

    public string Ayuda => $"{Nombre}\n{Asignacion}" + (NoVistos > 0 ? $"\n{NoVistos} sin leer" : "");
}

/// <summary>
/// Pantalla de WhatsApp (integraciones/whatsapp E3): las conversaciones de la sociedad agrupadas por móvil, como en WhatsApp, con los filtros
/// «No leídos» y «Sin asignar»; a la derecha el chat con la caja de texto libre de las 24 h, «Enviar plantilla…» y la asignación a un tercero
/// o a una reserva.
/// </summary>
public sealed class PantallaWhatsAppVM : ModeloVista, IPestanaTrabajo
{
    private readonly ModuloWhatsApp _modulo;
    private readonly Action _alCerrar;
    private object? _vista;
    private IReadOnlyList<ConversacionWhatsApp> _todas = [];
    private FiltroConversaciones _filtro;
    private string _busqueda = "";
    private FilaConversacionVM? _seleccionada;
    private EstadoVista _estado = EstadoVista.Cargando;
    private EstadoVista _estadoChat = EstadoVista.Vacio;
    private string _mensajeEstado = "";
    private string? _aviso;
    private bool _cargando;
    private int _carga;

    internal PantallaWhatsAppVM(ModuloWhatsApp modulo, Action alCerrar)
    {
        _modulo = modulo;
        _alCerrar = alCerrar;
        Redactor = new RedactorWhatsAppVM(modulo, () => CargarAsync(recoger: false), () => _ = EnviarPlantillaAsync());
        ActualizarCommand = new ComandoDelegado(() => _ = CargarAsync(recoger: true), () => !_cargando);
        AsignarTerceroCommand = new ComandoDelegado(() => _ = AsignarTerceroAsync(), () => _seleccionada is not null && _modulo.ElegirTercero is not null);
        AsignarReservaCommand = new ComandoDelegado(() => _ = AsignarReservaAsync(), () => _seleccionada is not null);
        QuitarAsignacionCommand = new ComandoDelegado(() => _ = QuitarAsignacionAsync(), () => _seleccionada is { SinAsignar: false });
        AbrirFichaCommand = new ComandoDelegado(() => { if (_seleccionada?.Conversacion.IdTercero is { } id) _modulo.AbrirFichaTercero?.Invoke(id); },
            () => _seleccionada?.Conversacion.IdTercero is not null && _modulo.AbrirFichaTercero is not null);
        _modulo.Cambiado += AlCambiar;
    }

    // ---------- IPestanaTrabajo ----------
    public string Titulo => "WhatsApp";
    public string Ayuda => "Mensajes de WhatsApp de la sociedad agrupados por móvil";
    public string Icono => "send";
    public bool TieneCambios => false;
    public bool GuardadoFallido => false;
    public object Vista => _vista ??= new Vistas.VistaPantallaWhatsApp { DataContext = this };
    public IReadOnlyList<string> DescribirCambios() => [];
    public Task<bool> GuardarAsync() => Task.FromResult(true);
    public void Descartar() { }

    public void AlCerrar()
    {
        _modulo.Cambiado -= AlCambiar;
        Redactor.Detener();
        _alCerrar();
    }

    // ---------- lista ----------
    public ObservableCollection<FilaConversacionVM> Conversaciones { get; } = [];
    public ObservableCollection<object> Elementos { get; } = [];
    public RedactorWhatsAppVM Redactor { get; }

    public FiltroConversaciones Filtro
    {
        get => _filtro;
        set { if (Fijar(ref _filtro, value)) { Avisar(nameof(FiltroTodas), nameof(FiltroNoLeidas), nameof(FiltroSinAsignar)); Filtrar(); } }
    }

    public bool FiltroTodas { get => _filtro == FiltroConversaciones.Todas; set { if (value) Filtro = FiltroConversaciones.Todas; } }
    public bool FiltroNoLeidas { get => _filtro == FiltroConversaciones.NoLeidas; set { if (value) Filtro = FiltroConversaciones.NoLeidas; } }
    public bool FiltroSinAsignar { get => _filtro == FiltroConversaciones.SinAsignar; set { if (value) Filtro = FiltroConversaciones.SinAsignar; } }

    public string TextoNoLeidas => _todas.Count(c => c.NoVistos > 0) is var n and > 0 ? $"No leídos {n}" : "No leídos";
    public string TextoSinAsignar => _todas.Count(c => c.SinAsignar) is var n and > 0 ? $"Sin asignar {n}" : "Sin asignar";

    public string Busqueda { get => _busqueda; set { if (Fijar(ref _busqueda, value ?? "")) Filtrar(); } }

    public FilaConversacionVM? Seleccionada
    {
        get => _seleccionada;
        set
        {
            if (!Fijar(ref _seleccionada, value)) return;
            Avisar(nameof(HaySeleccionada), nameof(NombreChat), nameof(AsignacionChat), nameof(InicialesChat), nameof(EsTercero));
            CommandManager.InvalidateRequerySuggested();
            ChatCargado = CargarChatAsync(marcarVistos: true);
        }
    }

    /// <summary>La última lectura del chat elegido (para esperarla en las pruebas).</summary>
    internal Task ChatCargado { get; private set; } = Task.CompletedTask;

    public bool HaySeleccionada => _seleccionada is not null;
    public bool EsTercero => _seleccionada?.Conversacion.IdTercero is not null;
    public string NombreChat => _seleccionada?.Nombre ?? "";
    public string AsignacionChat => _seleccionada?.Asignacion ?? "";
    public string InicialesChat => _seleccionada?.Iniciales ?? "";

    public EstadoVista Estado { get => _estado; private set => Fijar(ref _estado, value); }
    public EstadoVista EstadoChat { get => _estadoChat; private set => Fijar(ref _estadoChat, value); }
    public string MensajeEstado { get => _mensajeEstado; private set => Fijar(ref _mensajeEstado, value); }
    public string? Aviso { get => _aviso; private set { if (Fijar(ref _aviso, value)) Avisar(nameof(HayAviso)); } }
    public bool HayAviso => !string.IsNullOrWhiteSpace(_aviso);

    public ICommand ActualizarCommand { get; }
    public ICommand AsignarTerceroCommand { get; }
    public ICommand AsignarReservaCommand { get; }
    public ICommand QuitarAsignacionCommand { get; }
    public ICommand AbrirFichaCommand { get; }

    /// <summary>Se ha vuelto a pintar el chat: la vista baja al último mensaje.</summary>
    public event EventHandler? Pintado;

    private void AlCambiar(object? sender, EventArgs e) => UltimaCarga = CargarAsync(recoger: false);

    /// <summary>La última relectura por un cambio de fuera (para esperarla en las pruebas).</summary>
    internal Task UltimaCarga { get; private set; } = Task.CompletedTask;

    /// <summary>Lee las conversaciones (con <paramref name="recoger"/>, antes recoge del intermediario) y el chat elegido.</summary>
    public async Task CargarAsync(bool recoger)
    {
        var carga = ++_carga;
        _cargando = true;
        if (Conversaciones.Count == 0) Estado = EstadoVista.Cargando;
        try
        {
            var servicio = _modulo.Contexto.Servicio;
            if (recoger)
            {
                var r = await servicio.RecogerAsync(_modulo.Contexto.IdSociedad);
                Aviso = r.EsCorrecto ? null : r.Errores[0].Mensaje + (r.Errores[0].AccionCorrectora is { } a ? " " + a : "");
            }
            var todas = await servicio.ConversacionesAsync(_modulo.Contexto.IdSociedad);
            if (carga != _carga) return;
            _todas = todas;
            Avisar(nameof(TextoNoLeidas), nameof(TextoSinAsignar));
            Filtrar();
            MensajeEstado = "Todavía no hay mensajes de WhatsApp. Los que escriban los clientes al número de la sociedad aparecerán aquí; pulsa «Actualizar» para recogerlos ya.";
            Estado = todas.Count == 0 ? EstadoVista.Vacio : EstadoVista.Contenido;
            await CargarChatAsync(marcarVistos: false);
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

    private void Filtrar()
    {
        var hoy = _modulo.Contexto.Servicio.Ahora;
        var q = _busqueda.Trim();
        var digitos = new string(q.Where(char.IsDigit).ToArray());
        var lista = _todas.Where(c => _filtro switch
            {
                FiltroConversaciones.NoLeidas => c.NoVistos > 0,
                FiltroConversaciones.SinAsignar => c.SinAsignar,
                _ => true,
            })
            .Where(c => q.Length == 0 || c.Nombre.Contains(q, StringComparison.CurrentCultureIgnoreCase) || (c.NombrePerfil?.Contains(q, StringComparison.CurrentCultureIgnoreCase) ?? false)
                        || c.UltimoTexto.Contains(q, StringComparison.CurrentCultureIgnoreCase) || (digitos.Length >= 3 && c.Movil.Contains(digitos, StringComparison.Ordinal)))
            .ToList();
        var movil = _seleccionada?.Movil;
        Conversaciones.Clear();
        foreach (var c in lista) Conversaciones.Add(new FilaConversacionVM(c, hoy));
        // Conserva la conversación elegida (con sus datos al día) sin volver a cargar el chat.
        _seleccionada = movil is null ? null : Conversaciones.FirstOrDefault(f => f.Movil == movil) ?? (_todas.FirstOrDefault(c => c.Movil == movil) is { } fuera ? new FilaConversacionVM(fuera, hoy) : null);
        Avisar(nameof(Seleccionada), nameof(HaySeleccionada), nameof(NombreChat), nameof(AsignacionChat), nameof(InicialesChat), nameof(EsTercero));
    }

    /// <summary>Abre la conversación de ese móvil (desde el aviso de Inicio o al asignar).</summary>
    public void Elegir(string movil)
    {
        if (Conversaciones.FirstOrDefault(f => f.Movil == movil) is { } f) Seleccionada = f;
    }

    private async Task CargarChatAsync(bool marcarVistos)
    {
        if (_seleccionada is not { } fila)
        {
            Elementos.Clear();
            Redactor.Fijar(null, null);
            EstadoChat = EstadoVista.Vacio;
            return;
        }
        try
        {
            var servicio = _modulo.Contexto.Servicio;
            var mensajes = await servicio.MensajesDeMovilAsync(_modulo.Contexto.IdSociedad, fila.Movil);
            if (_seleccionada?.Movil != fila.Movil) return;
            Elementos.Clear();
            foreach (var e in HistorialWhatsApp.ConSeparadores(mensajes, servicio.Ahora, _modulo.AbrirFichero)) Elementos.Add(e);
            Redactor.Fijar(fila.Movil, mensajes.Where(m => !m.Enviado).Select(m => (DateTime?)m.Fecha).LastOrDefault());
            EstadoChat = EstadoVista.Contenido;
            Pintado?.Invoke(this, EventArgs.Empty);
            if (marcarVistos && fila.NoVistos > 0)
            {
                await servicio.MarcarVistosAsync(_modulo.Contexto.IdSociedad, fila.Movil);
                _modulo.AvisarCambio();
            }
        }
        catch (Exception ex)
        {
            _modulo.Dialogos.MostrarErrores("WhatsApp", [ErrorDeExcepcion.Explicar(ex, "WhatsApp.ErrorChat", "No he podido leer esta conversación.",
                "Ha fallado la lectura de la base de datos.", "Elige otra vez la conversación; si sigue, copia este mensaje para consultarlo.")]);
        }
    }

    private async Task EnviarPlantillaAsync()
    {
        if (_seleccionada is not { } f) return;
        await _modulo.EnviarAMovilAsync(f.Movil, f.Nombre, f.Conversacion.IdTercero);
    }

    internal async Task AsignarTerceroAsync()
    {
        if (_seleccionada is not { } f || _modulo.ElegirTercero?.Invoke($"Asignar los WhatsApp de {ConversacionWhatsApp.MovilVisible(f.Movil)} a un tercero") is not { } t) return;
        await AsignarAsync(f, t.Id, null, $"Conversación de {ConversacionWhatsApp.MovilVisible(f.Movil)} asignada a {t.Nombre}.");
    }

    private async Task AsignarReservaAsync()
    {
        if (_seleccionada is not { } f) return;
        try
        {
            var reservas = await _modulo.Contexto.Servicio.ReservasCercanasAsync(_modulo.Contexto.IdSociedad);
            if (reservas.Count == 0)
            {
                _modulo.Dialogos.MostrarErrores("Asignar a una reserva", [new Nucleo.Resultados.Error("WhatsApp.SinReservas", "No hay reservas con entrada en los dos meses anteriores ni en los dos siguientes.",
                    "WhatsApp", "Solo se ofrecen las reservas cercanas a hoy.", "Asígnala a un tercero o importa antes las reservas de Avaibook.")]);
                return;
            }
            if (_modulo.Dialogos.ElegirReserva($"Asignar los WhatsApp de {ConversacionWhatsApp.MovilVisible(f.Movil)} a una reserva", reservas) is not { } r) return;
            await AsignarAsync(f, null, r.Id, $"Conversación de {ConversacionWhatsApp.MovilVisible(f.Movil)} asignada a la reserva de {r.Titular ?? r.Referencia}.");
        }
        catch (Exception ex)
        {
            _modulo.Dialogos.MostrarErrores("Asignar a una reserva", [ErrorDeExcepcion.Explicar(ex, "WhatsApp.ErrorReservas", "No he podido leer las reservas.",
                "Ha fallado la lectura de la base de datos.", "Vuelve a pulsar «Asignar a reserva…»; si sigue, copia este mensaje para consultarlo.")]);
        }
    }

    private async Task QuitarAsignacionAsync()
    {
        if (_seleccionada is not { } f) return;
        var r = _modulo.Dialogos.Preguntar("Quitar la asignación", $"¿Dejar sin asignar los WhatsApp de {ConversacionWhatsApp.MovilVisible(f.Movil)}?",
            [$"Ahora están en {f.Nombre}. Dejarán de verse en su ficha y pasarán a «Sin asignar»."],
            new OpcionMensaje("Quitar la asignación", "Deja la conversación sin asignar", Principal: true), new OpcionMensaje("Cancelar", "No cambia nada", Cancelar: true));
        if (r != 0) return;
        await AsignarAsync(f, null, null, $"Conversación de {ConversacionWhatsApp.MovilVisible(f.Movil)} sin asignar.");
    }

    private async Task AsignarAsync(FilaConversacionVM f, int? idTercero, int? idReserva, string aviso)
    {
        try
        {
            await _modulo.Contexto.Servicio.AsignarAsync(_modulo.Contexto.IdSociedad, f.Movil, idTercero, idReserva);
            _modulo.Contexto.Avisar(aviso);
            if (f.Conversacion.IdTercero is { } antes) await _modulo.RefrescarAsync(antes);
            if (idTercero is not null) await _modulo.RefrescarAsync(idTercero);
            else _modulo.AvisarCambio();
        }
        catch (Exception ex)
        {
            _modulo.Dialogos.MostrarErrores("Asignar la conversación", [ErrorDeExcepcion.Explicar(ex, "WhatsApp.ErrorAsignar", "No he podido asignar la conversación.",
                "Ha fallado la escritura en la base de datos.", "Vuelve a probar; si sigue, copia este mensaje para consultarlo.")]);
        }
    }
}
