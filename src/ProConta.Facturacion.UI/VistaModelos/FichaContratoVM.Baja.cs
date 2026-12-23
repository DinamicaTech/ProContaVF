using System.Windows.Input;
using ProConta.Facturacion.Contratos;
using ProConta.Nucleo.Resultados;
using ProConta.UI.Base.Comandos;
using ProConta.UI.Base.Controles;
using ProConta.UI.Base.Formato;

namespace ProConta.Facturacion.UI.VistaModelos;

/// <summary>
/// La ficha en modo baja (facturacion/contratos/baja-de-contrato): el acuerdo de baja es un contrato de un tipo de baja, así que usa la misma
/// ficha (cláusulas, faltan, documento en vivo, generar y enviar); la pestaña Datos enseña los datos de la baja en vez de los del alquiler, y
/// «Confirmar la baja» cierra la factura programada cuando el cliente ha firmado.
/// </summary>
public sealed partial class FichaContratoVM
{
    private string _bajaFecha = "", _bajaMotivoTexto = "", _bajaDesperfectos = "", _bajaPendiente = "", _bajaConceptoPendiente = "", _bajaFianza = "", _bajaRetenido = "";
    private string _bajaMotivoRetencion = "", _bajaIban = "", _bajaDias = "";
    private MotivoBaja _bajaMotivo = MotivoBaja.Todos[0];
    private OpcionContrato _bajaDestino = DestinosBaja[0], _bajaUltimoMes = UltimosMeses[0];
    private bool _bajaContinuidad, _bajaConDesperfectos;
    private ContratoAlquiler? _origen;
    private ICommand? _confirmarBaja, _deshacerBaja, _abrirOrigen;

    private static readonly IReadOnlyList<OpcionContrato> DestinosBaja =
    [
        new("Se devuelve al arrendatario", DestinosFianza.Devolucion),
        new("El arrendador se queda la fianza", DestinosFianza.Retencion),
        new("Pasa al contrato nuevo", DestinosFianza.Traspaso),
    ];

    private static readonly IReadOnlyList<OpcionContrato> UltimosMeses =
    [
        new("Mes completo", UltimoMesBaja.Completo),
        new("Prorratear por días", UltimoMesBaja.Prorrata),
    ];

    public bool EsBaja => _original.EsBaja;
    public bool NoEsBaja => !_original.EsBaja;
    public bool BajaConfirmada => _original.Baja?.Confirmada == true;
    /// <summary>Los datos de la baja se cambian mientras no está confirmada.</summary>
    public bool BajaEditable => _puedeEditar && !BajaConfirmada;

    private IReadOnlyList<TipoContrato> TiposOfrecidos() =>
        _biblioteca is null ? [] : _original.EsBaja ? _biblioteca.TiposBaja : _biblioteca.TiposAlta;

    public IReadOnlyList<MotivoBaja> MotivosBaja => MotivoBaja.Todos;
    public IReadOnlyList<OpcionContrato> DestinosFianzaBaja => DestinosBaja;
    public IReadOnlyList<OpcionContrato> OpcionesUltimoMes => UltimosMeses;

    public string BajaFechaEfecto { get => _bajaFecha; set { if (Editar(ref _bajaFecha, value)) AvisarBaja(); } }
    public MotivoBaja BajaMotivo { get => _bajaMotivo; set { if (value is not null && Fijar(ref _bajaMotivo, value)) { Cambiado(); AvisarBaja(); } } }
    public bool BajaMotivoEsOtro => _bajaMotivo.Codigo == MotivoBaja.Otro;
    public string BajaMotivoTexto { get => _bajaMotivoTexto; set => Editar(ref _bajaMotivoTexto, value); }
    public OpcionContrato BajaUltimoMes { get => _bajaUltimoMes; set { if (value is not null && Fijar(ref _bajaUltimoMes, value)) { Cambiado(componer: false); AvisarBaja(); } } }
    public bool BajaContinuidad { get => _bajaContinuidad; set { if (Fijar(ref _bajaContinuidad, value)) Cambiado(); } }
    public bool BajaConDesperfectos { get => _bajaConDesperfectos; set { if (Fijar(ref _bajaConDesperfectos, value)) Cambiado(); } }
    public string BajaDesperfectos { get => _bajaDesperfectos; set => Editar(ref _bajaDesperfectos, value); }
    public string BajaImportePendiente { get => _bajaPendiente; set => Editar(ref _bajaPendiente, value); }
    public string BajaConceptoPendiente { get => _bajaConceptoPendiente; set => Editar(ref _bajaConceptoPendiente, value); }
    public string BajaImporteFianza { get => _bajaFianza; set { if (Editar(ref _bajaFianza, value)) AvisarBaja(); } }
    public OpcionContrato BajaDestinoFianza { get => _bajaDestino; set { if (value is not null && Fijar(ref _bajaDestino, value)) { Cambiado(); AvisarBaja(); } } }
    public bool BajaSeDevuelve => _bajaDestino.Valor == DestinosFianza.Devolucion;
    public bool BajaConMotivoRetencion => _bajaDestino.Valor != DestinosFianza.Traspaso;
    public string BajaImporteRetenido { get => _bajaRetenido; set { if (Editar(ref _bajaRetenido, value)) AvisarBaja(); } }
    public string BajaMotivoRetencion { get => _bajaMotivoRetencion; set => Editar(ref _bajaMotivoRetencion, value); }
    public string BajaIbanDevolucion { get => _bajaIban; set => Editar(ref _bajaIban, value); }
    public string BajaDiasDevolucion { get => _bajaDias; set { if (Editar(ref _bajaDias, value)) AvisarBaja(); } }

    private void AvisarBaja() => Avisar(nameof(BajaMotivoEsOtro), nameof(BajaSeDevuelve), nameof(BajaConMotivoRetencion), nameof(TextoUltimoDia), nameof(TextoUltimoMes),
        nameof(BajaAMitadDeMes), nameof(TextoFianzaBaja), nameof(TextoConfirmacion), nameof(BajaConfirmada), nameof(BajaEditable));

    public string TextoOrigen => _origen is null ? "—"
        : $"{_origen.Rotulo} · inicio {(_origen.FechaInicio is { } i ? Formatos.Fecha(i) : "—")} · renta {(_origen.Renta is decimal r ? Formatos.Importe(r) : "—")}" +
          (_origen.IdFacturaProgramada is int p ? $" · programada {Programadas.FacturaProgramada.RotuloDe(p)}" : " · sin factura programada");

    public string TextoUltimoDia => ConstruirBaja()?.UltimoDia is { } u ? TextosContrato.FechaLarga(u) : "—";
    public bool BajaAMitadDeMes => ConstruirBaja()?.AMitadDeMes == true;

    /// <summary>Qué pasará con la factura del mes de la baja, según la fecha y la opción elegida.</summary>
    public string TextoUltimoMes
    {
        get
        {
            if (ConstruirBaja() is not { FechaEfecto: { } f } b) return "Escribe la fecha de la baja para ver cómo queda la última factura.";
            if (!b.AMitadDeMes) return $"La baja es el día 1: la factura de {TextosContrato.Mes(f.Month)} ya no se genera y la última es la del mes anterior.";
            var dias = DateTime.DaysInMonth(f.Year, f.Month);
            var renta = _origen?.Renta;
            return b.UltimoMes == UltimoMesBaja.Prorrata
                ? $"Si la factura de {TextosContrato.Mes(f.Month)} aún no está generada, sale en borrador solo por {b.DiasUltimoMes} de {dias} días" +
                  (renta is decimal r ? $" ({Formatos.Importe(b.Prorratear(r))} de renta)" : "") + ". Si ya está generada, no se toca."
                : $"La última factura es la del día 1 de {TextosContrato.Mes(f.Month)}, por el mes entero. Si ya está generada, no se toca.";
        }
    }

    public string TextoFianzaBaja
    {
        get
        {
            if (ConstruirBaja() is not { ImporteFianza: decimal fianza } b) return "—";
            return b.DestinoFianza switch
            {
                DestinosFianza.Retencion => $"No se devuelve nada: el arrendador se queda {Formatos.Importe(fianza)}.",
                DestinosFianza.Traspaso => $"{Formatos.Importe(fianza)} pasan como fianza al contrato nuevo.",
                _ => $"Se devuelven {Formatos.Importe(b.ADevolver)}" + (b.Retenido > 0 ? $" ({Formatos.Importe(fianza)} menos {Formatos.Importe(b.Retenido)})" : "") +
                     (b.FechaEfecto is { } f && b.DiasDevolucion is int d ? $", antes del {Formatos.Fecha(f.AddDays(d))}." : "."),
            };
        }
    }

    public string TextoConfirmacion => _original.Baja switch
    {
        null => "",
        { Confirmada: true } b => $"Baja confirmada el {Formatos.Fecha(b.FechaConfirmacion!.Value)} por {b.OperadorConfirmacion}." +
                                  (string.IsNullOrWhiteSpace(b.ResultadoConfirmacion) ? "" : Environment.NewLine + b.ResultadoConfirmacion),
        _ when _original.FechaGeneracion is null => "Genera el acuerdo, envíalo a firmar y, cuando esté firmado, confirma la baja: es entonces cuando se cierra la factura programada y el contrato pasa a «De baja».",
        _ => "Cuando el cliente haya firmado el acuerdo, confirma la baja: se cierra la factura programada, el contrato pasa a «De baja» y queda anotado el destino de la fianza.",
    };

    public ICommand ConfirmarBajaCommand => _confirmarBaja ??= new ComandoDelegado(() => _ = ConfirmarBajaAsync(), () => _puedeEditar && !_cargando && EsBaja && !BajaConfirmada);
    public ICommand DeshacerBajaCommand => _deshacerBaja ??= new ComandoDelegado(() => _ = DeshacerBajaAsync(), () => _puedeEditar && !_cargando && BajaConfirmada);
    public ICommand AbrirOrigenCommand => _abrirOrigen ??= new ComandoDelegado(() => { if (_original.Baja is { } b) _modulo.AbrirContrato(b.IdContratoOrigen); }, () => EsBaja);

    /// <summary>Abre el acuerdo de baja de un contrato: el que ya tenga o uno nuevo sin guardar.</summary>
    internal async Task BajaDeAsync(int idContrato)
    {
        try
        {
            _cargando = true;
            Estado = EstadoVista.Cargando;
            await PrepararAsync();
            var r = await _servicio.PrepararBajaAsync(idContrato);
            if (!r.EsCorrecto)
            {
                Estado = EstadoVista.Error;
                Avisar(nameof(TituloEstado));
                MensajeEstado = string.Join(Environment.NewLine, r.Errores.Select(e => e.TextoOperador()));
                return;
            }
            await Mostrar(r.Valor);
            _tieneCambios = r.Valor.EsNuevo;
            Avisar(nameof(TieneCambios), nameof(Ayuda));
        }
        catch (Exception ex) when (ex is ProConta.Datos.Persistencia.ExcepcionDatos or InvalidOperationException)
        {
            Fallo(ex);
        }
    }

    private async Task CargarBajaAsync(ContratoAlquiler c)
    {
        if (c.Baja is not { } b) { _origen = null; return; }
        _origen = await _servicio.CargarAsync(b.IdContratoOrigen);
        _bajaFecha = TextoFecha(b.FechaEfecto);
        _bajaMotivo = MotivoBaja.Todos.FirstOrDefault(m => m.Codigo == b.Motivo) ?? MotivoBaja.Todos[0];
        _bajaMotivoTexto = b.MotivoTexto ?? "";
        _bajaContinuidad = b.ConContinuidad;
        _bajaConDesperfectos = b.ConDesperfectos;
        _bajaDesperfectos = b.Desperfectos ?? "";
        _bajaPendiente = b.ImportePendiente is decimal p ? Formatos.Numero(p) : "";
        _bajaConceptoPendiente = b.ConceptoPendiente ?? "";
        _bajaFianza = b.ImporteFianza is decimal f ? Formatos.Numero(f) : "";
        _bajaDestino = DestinosBaja.FirstOrDefault(d => d.Valor == b.DestinoFianza) ?? DestinosBaja[0];
        _bajaRetenido = b.ImporteRetenido is decimal r ? Formatos.Numero(r) : "";
        _bajaMotivoRetencion = b.MotivoRetencion ?? "";
        _bajaIban = b.IbanDevolucion ?? "";
        _bajaDias = TextoEntero(b.DiasDevolucion);
        _bajaUltimoMes = UltimosMeses.FirstOrDefault(u => u.Valor == b.UltimoMes) ?? UltimosMeses[0];
    }

    private static decimal? Importe(string texto) => texto.Trim().Length > 0 && Formatos.LeerImporte(texto, out var v) ? v : null;

    /// <summary>Los datos de la baja tal como están en pantalla (null si la ficha no es de una baja).</summary>
    private DatosBaja? ConstruirBaja()
    {
        if (_original.Baja is not { } original) return null;
        var b = original.Clonar();
        b.FechaEfecto = Fecha(_bajaFecha);
        b.Motivo = _bajaMotivo.Codigo;
        b.MotivoTexto = BajaMotivoEsOtro ? Vacio(_bajaMotivoTexto) : null;
        b.ConContinuidad = _bajaContinuidad;
        b.ConDesperfectos = _bajaConDesperfectos;
        b.Desperfectos = _bajaConDesperfectos ? Vacio(_bajaDesperfectos) : null;
        b.ImportePendiente = Importe(_bajaPendiente);
        b.ConceptoPendiente = Vacio(_bajaConceptoPendiente);
        b.ImporteFianza = Importe(_bajaFianza);
        b.DestinoFianza = _bajaDestino.Valor;
        b.ImporteRetenido = BajaSeDevuelve ? Importe(_bajaRetenido) : null;
        b.MotivoRetencion = BajaConMotivoRetencion ? Vacio(_bajaMotivoRetencion) : null;
        b.IbanDevolucion = Vacio(_bajaIban);
        b.DiasDevolucion = Entero(_bajaDias);
        b.UltimoMes = _bajaUltimoMes.Valor;
        return b;
    }

    private void ErroresDeFormatoBaja(Action<string, bool, string, string> revisar)
    {
        if (!EsBaja) return;
        revisar(_bajaFecha, Fecha(_bajaFecha) is not null, "Fecha de la baja", "Escribe la fecha como día/mes/año (por ejemplo 1/3/2027).");
        foreach (var (t, n) in new[] { (_bajaPendiente, "Importe pendiente"), (_bajaFianza, "Fianza depositada"), (_bajaRetenido, "Importe que se descuenta") })
            revisar(t, Formatos.LeerImporte(t, out _), n, "Escribe un importe, por ejemplo 780,00.");
        revisar(_bajaDias, Entero(_bajaDias) is not null, "Plazo de devolución (días)", "Escribe un número entero.");
    }

    private async Task ConfirmarBajaAsync()
    {
        if ((_tieneCambios || _original.EsNuevo) && !await GuardarAsync()) return;
        if (_original.Baja is not { } b) return;
        var detalles = new List<string>
        {
            TextoUltimoMes,
            "Las facturas ya emitidas no se modifican.",
            $"Fianza: {TextoFianzaBaja}",
            "Se puede deshacer después con «Deshacer la baja».",
        };
        var o = _modulo.Dialogos.Preguntar("Confirmar la baja", $"¿Confirmo la baja del contrato {ContratoAlquiler.RotuloDe(b.IdContratoOrigen)}" +
            (b.FechaEfecto is { } f ? $" desde el {Formatos.Fecha(f)}?" : "?"), detalles,
            new OpcionMensaje("Confirmar la baja", "El acuerdo ya está firmado: cierra la factura programada y deja el contrato de baja", Principal: true),
            new OpcionMensaje("Cancelar", "No cambia nada", Cancelar: true));
        if (o != 0) return;
        var r = await _servicio.ConfirmarBajaAsync(_original.Id, _modulo.Servicios.Actor, _modulo.Servicios.Trabajo);
        if (!r.EsCorrecto)
        {
            _modulo.Dialogos.MostrarErrores("No he confirmado la baja", r.Errores);
            return;
        }
        await Mostrar(r.Valor.Acuerdo);
        _modulo.ContratoGuardado(this, false);
        _modulo.ProgramadaCambiada(_origen?.IdFacturaProgramada);
        _modulo.Dialogos.Preguntar("Baja confirmada", "La baja está confirmada.", r.Valor.Mensaje.Split(Environment.NewLine), AvisoErrores.Entendido);
    }

    private async Task DeshacerBajaAsync()
    {
        if (_original.Baja is not { } b) return;
        var o = _modulo.Dialogos.Preguntar("Deshacer la baja", $"¿Deshago la baja del contrato {ContratoAlquiler.RotuloDe(b.IdContratoOrigen)}?",
            ["El contrato vuelve a estar vigente y su factura programada recupera la fecha final que tenía.",
             "La tarea de la fianza y la última cuota prorrateada, si se crearon, se quedan: elimínalas desde sus pantallas si ya no proceden.",
             "El acuerdo de baja se queda sin confirmar, para corregirlo y volver a confirmarlo o para eliminarlo."],
            new OpcionMensaje("Deshacer la baja", "Devuelve el contrato y su programada a como estaban"), new OpcionMensaje("Cancelar", "No cambia nada", Principal: true, Cancelar: true));
        if (o != 0) return;
        var r = await _servicio.DeshacerBajaAsync(_original.Id, _modulo.Servicios.Actor);
        if (!r.EsCorrecto)
        {
            _modulo.Dialogos.MostrarErrores("No he deshecho la baja", r.Errores);
            return;
        }
        await Mostrar(r.Valor.Acuerdo);
        _modulo.ContratoGuardado(this, false);
        _modulo.ProgramadaCambiada(_origen?.IdFacturaProgramada);
        _modulo.Dialogos.Preguntar("Baja deshecha", "La baja está deshecha.", r.Valor.Mensaje.Split(Environment.NewLine), AvisoErrores.Entendido);
    }
}
