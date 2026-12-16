using System.Globalization;
using System.Windows.Input;
using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Resultados;
using ProConta.Terceros.Busqueda;
using ProConta.UI.Base.Comandos;
using ProConta.UI.Base.Controles;
using ProConta.UI.Base.Modelos;

namespace ProConta.Tareas.UI;

/// <summary>Ventana de alta y edición de una tarea (maqueta v2, 2026-12-15): qué, cuándo, aviso, repetición, vínculo, documento y notas.</summary>
public sealed class EdicionTareaVM : ModeloVista
{
    public const int NoSeRepite = 0, CadaAnio = 1, CadaVariosMeses = 2;

    private readonly ContextoTareas _contexto;
    private readonly IDialogosBase _dialogos;
    private readonly Tarea _original;
    private string _titulo, _dias, _meses, _notas;
    private DateTime? _vence;
    private int _repeticion;
    private TipoVinculoTarea _tipo;
    private ElementoVinculo? _activo, _contrato;
    private VinculoTarea? _tercero;
    private int? _idDocumento;
    private string _documento, _errores = "";
    private bool _guardando;

    internal EdicionTareaVM(ContextoTareas contexto, Tarea t, IReadOnlyList<ElementoVinculo> activos, IReadOnlyList<ElementoVinculo> contratos, IDialogosBase dialogos)
    {
        (_contexto, _dialogos, _original, Activos, Contratos) = (contexto, dialogos, t, activos, contratos);
        _titulo = t.Titulo;
        _notas = t.Notas ?? "";
        _vence = t.Vencimiento == default ? null : t.Vencimiento;
        _dias = t.DiasAviso.ToString(CultureInfo.InvariantCulture);
        _repeticion = t.CadaMeses switch { null => NoSeRepite, 12 => CadaAnio, _ => CadaVariosMeses };
        _meses = (t.CadaMeses is int m and not 12 ? m : 3).ToString(CultureInfo.InvariantCulture);
        _tipo = t.Vinculo?.Tipo ?? TipoVinculoTarea.Ninguno;
        if (_tipo == TipoVinculoTarea.Activo) _activo = activos.FirstOrDefault(a => a.Id == t.Vinculo!.Id);
        if (_tipo == TipoVinculoTarea.Contrato) _contrato = contratos.FirstOrDefault(c => c.Id == t.Vinculo!.Id);
        if (_tipo == TipoVinculoTarea.Tercero) _tercero = t.Vinculo;
        _idDocumento = t.IdDocumento;
        _documento = t.TituloDocumento ?? "";
        GuardarCommand = new ComandoDelegado(() => _ = GuardarAsync(), () => !_guardando);
        BuscarTerceroCommand = new ComandoDelegado(BuscarTercero);
        VaciarTerceroCommand = new ComandoDelegado(() => PonerTercero(null));
        ElegirDocumentoCommand = new ComandoDelegado(() => _ = ElegirDocumentoAsync(), () => _contexto.ElegirDocumento is not null);
        QuitarDocumentoCommand = new ComandoDelegado(() => PonerDocumento(null, ""), () => _idDocumento is not null);
    }

    public string TituloVentana => _original.Id == 0 ? "Nueva tarea" : "Editar tarea";
    public IReadOnlyList<ElementoVinculo> Activos { get; }
    public IReadOnlyList<ElementoVinculo> Contratos { get; }

    public ICommand GuardarCommand { get; }
    public ICommand BuscarTerceroCommand { get; }
    public ICommand VaciarTerceroCommand { get; }
    public ICommand ElegirDocumentoCommand { get; }
    public ICommand QuitarDocumentoCommand { get; }

    /// <summary>Se ha guardado: la ventana se cierra.</summary>
    public event EventHandler? Guardada;

    /// <summary>Lo que ha cambiado al guardar; null mientras no se guarde.</summary>
    public CambioTareas? Resultado { get; private set; }

    public string Titulo { get => _titulo; set => Fijar(ref _titulo, value ?? ""); }
    public string Notas { get => _notas; set => Fijar(ref _notas, value ?? ""); }
    public DateTime? Vence { get => _vence; set { if (Fijar(ref _vence, value)) Avisar(nameof(Informacion)); } }
    public string DiasAviso { get => _dias; set { if (Fijar(ref _dias, value ?? "")) Avisar(nameof(Informacion)); } }

    /// <summary>0 no se repite, 1 cada año, 2 cada varios meses.</summary>
    public int Repeticion { get => _repeticion; set { if (Fijar(ref _repeticion, value)) Avisar(nameof(PideMeses), nameof(Informacion)); } }
    public bool PideMeses => _repeticion == CadaVariosMeses;
    public string Meses { get => _meses; set { if (Fijar(ref _meses, value ?? "")) Avisar(nameof(Informacion)); } }

    public bool SinVinculo { get => _tipo == TipoVinculoTarea.Ninguno; set => PonerTipo(TipoVinculoTarea.Ninguno, value); }
    public bool EsActivo { get => _tipo == TipoVinculoTarea.Activo; set => PonerTipo(TipoVinculoTarea.Activo, value); }
    public bool EsTercero { get => _tipo == TipoVinculoTarea.Tercero; set => PonerTipo(TipoVinculoTarea.Tercero, value); }
    public bool EsContrato { get => _tipo == TipoVinculoTarea.Contrato; set => PonerTipo(TipoVinculoTarea.Contrato, value); }
    public ElementoVinculo? Activo { get => _activo; set => Fijar(ref _activo, value); }
    public ElementoVinculo? Contrato { get => _contrato; set => Fijar(ref _contrato, value); }
    public string Tercero => _tercero?.Nombre ?? "";

    public bool TieneDocumento => _idDocumento is not null;
    public string Documento => TieneDocumento ? _documento : "Ninguno";
    public string TextoElegirDocumento => TieneDocumento ? "Cambiar…" : "Elegir…";

    public string Errores { get => _errores; private set => Fijar(ref _errores, value); }

    /// <summary>Desde qué día avisará y cuándo vencerá la siguiente.</summary>
    public string Informacion
    {
        get
        {
            if (_vence is not { } v) return "Pon la fecha y verás desde qué día avisará.";
            if (Numero(_dias) is not int dias || dias > ReglasTareas.MaximoDiasAviso) return $"Los días de aviso van de 0 a {ReglasTareas.MaximoDiasAviso}.";
            var aviso = $"Saldrá en Inicio desde el {ReglasTareas.Fecha(v.AddDays(-dias))}.";
            if (_repeticion == NoSeRepite) return aviso;
            if (CadaMeses is not (>= 1 and <= ReglasTareas.MaximoMeses and int meses)) return $"{aviso} Los meses de la repetición van de 1 a {ReglasTareas.MaximoMeses}.";
            // Si no se ha movido la fecha, la cadencia es la que ya tenía (puede estar aplazada).
            var (original, dia) = _original.Id != 0 && v.Date == _original.Vencimiento.Date ? (_original.VencimientoOriginal, _original.DiaCadencia) : (v, v.Day);
            return $"{aviso} Al marcarla como hecha se creará la siguiente, que vencerá el {ReglasTareas.Fecha(ReglasTareas.Siguiente(original, dia, meses, _contexto.Servicio.Hoy))}.";
        }
    }

    private int? CadaMeses => _repeticion switch { NoSeRepite => null, CadaAnio => 12, _ => Numero(_meses) ?? 0 };

    private static int? Numero(string s) => int.TryParse(s.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : null;

    private void PonerTipo(TipoVinculoTarea tipo, bool valor)
    {
        if (!valor || _tipo == tipo) return;
        _tipo = tipo;
        Avisar(nameof(SinVinculo), nameof(EsActivo), nameof(EsTercero), nameof(EsContrato));
    }

    private void PonerTercero(VinculoTarea? t)
    {
        _tercero = t;
        Avisar(nameof(Tercero));
    }

    private void BuscarTercero()
    {
        if (_contexto.Terceros?.Elegir(new PeticionTercero("Buscar tercero") { Explicacion = "Elige el tercero al que se vincula la tarea: se verá también en su ficha." }) is { } t)
            PonerTercero(new VinculoTarea(TipoVinculoTarea.Tercero, t.IdTercero, t.Nombre));
    }

    private async Task ElegirDocumentoAsync()
    {
        try { if (await _contexto.ElegirDocumento!() is { } d) PonerDocumento(d.Id, d.Titulo); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { MostrarFallo(ex, "No he podido leer los documentos."); }
    }

    private void PonerDocumento(int? id, string titulo)
    {
        (_idDocumento, _documento) = (id, titulo);
        Avisar(nameof(TieneDocumento), nameof(Documento), nameof(TextoElegirDocumento));
    }

    private void MostrarFallo(Exception ex, string mensaje) => _dialogos.MostrarErrores("Tareas", [ErrorDeExcepcion.Explicar(ex, "Tareas.Datos", mensaje,
        "Suele pasar si la base de datos no está disponible en este momento (red o disco).", "Espera un momento y repítelo; lo que has escrito sigue en la ventana.")]);

    private VinculoTarea? Vinculo => _tipo switch
    {
        TipoVinculoTarea.Activo when _activo is { } a => new(_tipo, a.Id, a.Nombre),
        TipoVinculoTarea.Contrato when _contrato is { } c => new(_tipo, c.Id, c.Nombre),
        TipoVinculoTarea.Tercero => _tercero,
        _ => null,
    };

    /// <summary>Guarda si está completa; si no, dice en la propia ventana qué falta.</summary>
    internal async Task GuardarAsync()
    {
        if (_guardando) return;
        var faltan = new List<string>();
        if (_titulo.Trim().Length == 0) faltan.Add("Escribe qué hay que hacer: es lo que saldrá en la lista y en Inicio.");
        if (_vence is null) faltan.Add("Falta la fecha de vencimiento: sin ella no se puede avisar.");
        if (Numero(_dias) is not (int dias and <= ReglasTareas.MaximoDiasAviso)) { faltan.Add($"Los días de aviso van de 0 (avisa el mismo día) a {ReglasTareas.MaximoDiasAviso}."); dias = 0; }
        if (CadaMeses is < 1 or > ReglasTareas.MaximoMeses) faltan.Add($"Los meses de la repetición van de 1 a {ReglasTareas.MaximoMeses}; si no se repite, elige «No se repite».");
        if (_tipo != TipoVinculoTarea.Ninguno && Vinculo is null)
            faltan.Add(_tipo switch
            {
                TipoVinculoTarea.Tercero => "Falta elegir el tercero: búscalo con la lupa, o elige «Nada» si la tarea no es de nadie.",
                TipoVinculoTarea.Activo => "Falta elegir el activo de la lista, o elige «Nada» si la tarea no es de ninguno.",
                _ => "Falta elegir el contrato de la lista, o elige «Nada» si la tarea no es de ninguno.",
            });
        Errores = string.Join(Environment.NewLine, faltan);
        if (faltan.Count > 0) return;

        _guardando = true;
        try
        {
            var r = await _contexto.Servicio.GuardarAsync(_original with
            {
                Titulo = _titulo, Notas = _notas, Vencimiento = _vence!.Value, DiasAviso = dias, CadaMeses = CadaMeses, Vinculo = Vinculo,
                IdDocumento = _idDocumento, TituloDocumento = TieneDocumento ? _documento : null,
            });
            if (!r.EsCorrecto) { _dialogos.MostrarErrores("No se ha guardado la tarea", r.Errores); return; }
            Resultado = r.Valor;
            Guardada?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { MostrarFallo(ex, "No he podido guardar la tarea."); }
        finally
        {
            _guardando = false;
            CommandManager.InvalidateRequerySuggested();
        }
    }
}
