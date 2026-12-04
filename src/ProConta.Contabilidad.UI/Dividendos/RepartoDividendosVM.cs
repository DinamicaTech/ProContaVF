using System.IO;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Input;
using ProConta.Contabilidad.Dividendos;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;
using ProConta.UI.Base.Comandos;
using ProConta.UI.Base.Contenedor;
using ProConta.UI.Base.Controles;
using ProConta.UI.Base.Formato;
using ProConta.UI.Base.Modelos;

namespace ProConta.Contabilidad.UI.Dividendos;

/// <summary>Contexto de la pantalla Reparto de dividendos y lo que abre fuera de ella.</summary>
public sealed record ContextoRepartoDividendos(ServicioDividendos Servicio, ContextoSociedadEjercicio Trabajo, string RazonSocial, Actor Actor, Action<string> Avisar)
{
    /// <summary>Muestra un asiento grabado.</summary>
    public Func<int, Task>? VerAsiento { get; init; }
    /// <summary>Abre el Diario con solo esos asientos a la vista (los de un reparto, uno por socio).</summary>
    public Func<IReadOnlyList<int>, Task>? VerAsientos { get; init; }
    /// <summary>Abre el Mayor de unas subcuentas.</summary>
    public Action<IReadOnlyList<string>>? AbrirMayor { get; init; }
    /// <summary>Lee los datos del acta de un reparto y dónde se guarda (null: sin acta).</summary>
    public ServicioActaDividendos? Actas { get; init; }
    /// <summary>Convierte el HTML del acta a PDF (el motor de informes, con WebView2).</summary>
    public Func<string, byte[]>? HtmlAPdf { get; init; }
    /// <summary>Abre un fichero con el programa de Windows que le corresponde.</summary>
    public Action<string>? AbrirFichero { get; init; }
    /// <summary>Abre los documentos vinculados a un reparto (el panel del gestor documental filtrado por ese reparto).</summary>
    public Action<int, DateTime>? AbrirDocumentosReparto { get; init; }
}

/// <summary>Diálogos de la pantalla (en pruebas se sustituyen por respuestas fijas).</summary>
public interface IDialogosRepartoDividendos : IDialogosBase
{
    string? PedirMotivo(string titulo, string explicacion);
    void Error(string titulo, string mensaje);

    /// <summary>Pide la hora de la junta para el acta (null: cancelar). Por omisión, la propuesta.</summary>
    string? PedirHora(string titulo, string explicacion, string propuesta) => propuesta;

    /// <summary>Elige un PDF (el acta firmada escaneada); null si se cancela.</summary>
    string? ElegirPdf(string titulo) => null;
}

/// <summary>Fila de la lista: un reparto confirmado, con sus pagos a cuenta imputados, lo pendiente de pagar y el estado de su acta.</summary>
public sealed class FilaRepartoDividendosVM(RepartoGuardado datos, ActaReparto? acta = null) : ModeloVista
{
    public RepartoGuardado Datos { get; } = datos;
    public ActaReparto ActaReparto { get; } = acta ?? new ActaReparto(datos.IdReparto, EstadoActa.SinGenerar, null, null);
    public string PagosImputados => Formatos.Importe(Datos.PagadoACuenta);
    public string Pendiente => Formatos.Importe(Datos.Pendiente);
    public string AyudaPendiente => Datos.Pendiente > 0m
        ? $"Al confirmar quedaron {Formatos.Importe(Datos.Pendiente)} netos por pagar en las 526 de los socios: " +
          string.Join(", ", Datos.Socios.Where(s => s.Pendiente > 0m).Select(s => $"{s.Nombre} {Formatos.Importe(s.Pendiente)}")) + ". Se pagan con «Pago de dividendos…» en Líneas N43."
        : "Lo repartido ya estaba pagado a cuenta: no quedó nada por pagar.";
    public string Acta => ActaReparto.Texto;
    public string AyudaActa => ActaReparto.Estado switch
    {
        EstadoActa.Firmada => "El acta firmada está adjunta (su última versión tiene el motivo «Firmada»). Clic derecho › «Abrir el acta».",
        EstadoActa.PendienteFirma => "El acta está generada pero falta la copia firmada: clic derecho › «Adjuntar el acta firmada…» y elige el PDF escaneado.",
        _ => "Aún no hay acta para este reparto: clic derecho › «Generar el acta…».",
    };
    public string Numero => Datos.IdReparto.ToString(CultureInfo.InvariantCulture);
    public int IdReparto => Datos.IdReparto;
    public string Fecha => Formatos.Fecha(Datos.Fecha);
    public DateTime FechaOrden => Datos.Fecha;
    public string Socios => string.Join(", ", Datos.Socios.Select(s => s.Nombre));
    public string Neto => Formatos.Importe(Datos.Neto);
    public string Retencion => Formatos.Importe(Datos.Retencion);
    public string Bruto => Formatos.Importe(Datos.Bruto);
    public string PorcentajeRetencion => Datos.PorcentajeRetencion.ToString("0.##", Formatos.Cultura) + " %";
    /// <summary>Números de todos los asientos del reparto, uno por socio: «1.204, 1.205».</summary>
    public string Asiento => string.Join(", ", Datos.IdAsientos.Select(n => n.ToString("#,##0", Formatos.Cultura)));
    public string AyudaAsiento => Datos.IdAsientos.Count switch
    {
        0 => "El reparto no tiene asientos grabados: corrígelo (doble clic) para volver a generarlos.",
        1 when Datos.Socios.Count > 1 => $"Asiento {Asiento}, único para todos los socios (grabado antes de pasar a un asiento por socio). Al corregir el reparto se graba uno por socio.",
        1 => $"Asiento {Asiento} del reparto. Clic derecho › «Ver el asiento».",
        _ => $"Un asiento por socio: {Asiento}. Clic derecho › «Ver el asiento» los abre todos en el Diario.",
    };
    public string Situacion => $"Confirmado el {Datos.FechaHora:dd/MM/yyyy HH:mm}" + (Datos.Operador is { } o ? $" por {o}" : "") + (Datos.Motivo is { } m ? $". Última corrección: {m}" : "");
}

/// <summary>Un socio en la ficha del reparto: casilla, %, lo pagado, el neto editable y lo calculado.</summary>
public sealed class SocioRepartoVM : ModeloVista
{
    private readonly RepartoDividendosVM _padre;
    private bool _incluido;
    private string _netoTexto;
    private ResultadoSocioDividendos? _resultado;

    internal SocioRepartoVM(RepartoDividendosVM padre, SocioParaReparto datos)
    {
        _padre = padre;
        Datos = datos;
        _incluido = datos.Incluido;
        _netoTexto = Formatos.Numero(datos.NetoPropuesto);
    }

    public SocioParaReparto Datos { get; }
    public int IdSocio => Datos.IdSocio;
    public string Nombre => Datos.Nombre;
    public string Participacion => Datos.Participacion.ToString("0.####", Formatos.Cultura) + " %";
    /// <summary>Lo pagado a cuenta sin imputar, más su parte del anticipo que se imputa.</summary>
    public decimal PagadoTotal => Datos.Pagado + _padre.AnticipoDe(IdSocio);
    public string Pagado => Formatos.ImporteOVacio(PagadoTotal);
    public string AyudaPagado => _padre.AnticipoDe(IdSocio) is > 0m and var a
        ? $"{Formatos.Importe(Datos.Pagado)} de pagos a cuenta sin imputar en su {Datos.CuentaDividendos} más {Formatos.Importe(a)} de su parte del anticipo que se imputa"
        : $"Pagos a cuenta sin imputar en su {Datos.CuentaDividendos} a la fecha (los de la lista de arriba)";
    public string Pendiente => Incluido && NetoValido ? Formatos.Importe(Neto - PagadoTotal) : "";
    public bool PendienteNegativo => Incluido && NetoValido && Neto - PagadoTotal < 0m;
    public string AyudaPendiente => !Incluido ? "" : Neto - PagadoTotal is var d && d > 0m
        ? $"Neto − pagado a cuenta: le quedan {Formatos.Importe(d)} por pagar, que quedan en el Haber de su {Datos.CuentaDividendos} y se pagan con «Pago de dividendos…» de Líneas N43"
        : d < 0m ? $"Tiene pagado más que su neto: el exceso de {Formatos.Importe(-d)} sigue en su {Datos.CuentaDividendos} para el siguiente reparto"
        : "Su neto ya está pagado a cuenta entero";
    internal void AvisarPagado() => Avisar(nameof(PagadoTotal), nameof(Pagado), nameof(AyudaPagado), nameof(Pendiente), nameof(PendienteNegativo), nameof(AyudaPendiente));
    public string Cuentas => Datos.Error is null ? $"{Datos.CuentaDividendos} · {Datos.CuentaRetencion}" : "";
    public bool Elegible => Datos.Error is null;

    public string Ayuda => Datos.Error ?? $"{Nombre}: {Participacion} del capital; dividendos a pagar en la {Datos.CuentaDividendos} y retención en la {Datos.CuentaRetencion}. " +
        (Datos.Pagado > 0m ? $"Tiene {Formatos.Importe(Datos.Pagado)} pagados a cuenta sin imputar (saldo deudor de su 526 a la fecha)." : "Su 526 no tiene pagos a cuenta sin imputar a la fecha.");

    /// <summary>Si entra en el reparto. Un socio sin subcuentas no puede entrar.</summary>
    public bool Incluido
    {
        get => _incluido;
        set { if (Elegible && Fijar(ref _incluido, value)) { AvisarPagado(); _padre.SociosCambiados(inclusion: true); } }
    }

    /// <summary>Lo que percibe el socio (neto). Por defecto, lo que ya tiene pagado.</summary>
    public string NetoTexto
    {
        get => _netoTexto;
        set { if (Fijar(ref _netoTexto, value ?? "")) { Avisar(nameof(NetoValido)); AvisarPagado(); _padre.SociosCambiados(); } }
    }

    public bool NetoValido => string.IsNullOrWhiteSpace(_netoTexto) || (Formatos.LeerImporte(_netoTexto, out var v) && v >= 0m);
    public decimal Neto => Formatos.LeerImporte(_netoTexto, out var v) ? v : 0m;

    internal void FijarNeto(decimal neto) { _netoTexto = Formatos.Numero(neto); Avisar(nameof(NetoTexto), nameof(NetoValido)); AvisarPagado(); }

    internal void FijarResultado(ResultadoSocioDividendos? r) { _resultado = r; Avisar(nameof(Bruto), nameof(Retencion)); }

    public string Bruto => _resultado is { } r ? Formatos.Importe(r.Bruto) : "";
    public string Retencion => _resultado is { } r ? Formatos.Importe(r.Retencion) : "";
}

/// <summary>Un pago a cuenta en la ficha: sin imputar (o el resto que le queda) o, con «Ver también los ya imputados», cubierto por un reparto anterior.</summary>
public sealed class FilaPagoACuentaVM(PagoACuenta datos) : ModeloVista
{
    public PagoACuenta Datos { get; } = datos;
    public string Fecha => Formatos.Fecha(Datos.Fecha);
    public DateTime FechaOrden => Datos.Fecha;
    public string Socio => Datos.Socio;
    public string Cuenta => Datos.Cuenta;
    public string Concepto => Datos.Concepto;
    public string Importe => Formatos.Importe(Datos.Importe);
    public string SinImputar => Formatos.ImporteOVacio(Datos.Pendiente);
    public bool Imputado => Datos.Imputado;
    public string Situacion => Datos.Imputado ? $"Imputado: {string.Join(", ", Datos.CubiertoPor)}"
        : Datos.Parcial ? $"Imputado en parte ({string.Join(", ", Datos.CubiertoPor)}); quedan {Formatos.Importe(Datos.Pendiente)}"
        : "Sin imputar";
    public string Ayuda => $"Asiento {Datos.IdAsiento} · {Datos.Concepto}: {Situacion}";
}

/// <summary>Opción del desplegable del anticipo: «Todos, por participación» (sin socio) o un socio.</summary>
public sealed record OpcionSocioAnticipo(int? IdSocio, string Nombre)
{
    public const string TextoTodos = "Todos, por participación";
    public static OpcionSocioAnticipo Todos { get; } = new(null, TextoTodos);
    public override string ToString() => Nombre;
}

/// <summary>Qué es una fila del asiento propuesto: el título de un asiento (uno por socio), una línea o el total de un asiento.</summary>
public enum TipoFilaDividendos { Linea, Cabecera, Total }

/// <summary>Fila del asiento propuesto, agrupado por socio: el título de cada asiento, sus líneas y su total.</summary>
public sealed record FilaLineaDividendosVM(string Cuenta, string Concepto, string Debe, string Haber, TipoFilaDividendos Tipo = TipoFilaDividendos.Linea)
{
    public bool EsCabecera => Tipo == TipoFilaDividendos.Cabecera;
    public bool EsTotal => Tipo == TipoFilaDividendos.Total;
    public bool EsLinea => Tipo == TipoFilaDividendos.Linea;
}

/// <summary>
/// Pantalla Contabilidad › Reparto de dividendos (contabilidad/procesos/aplicacion-resultado 2026-11-16 17:55): los repartos del ejercicio de
/// trabajo; «Nuevo reparto…» en la cabecera abre la ficha de uno nuevo y elegir uno de la lista abre la suya para corregirlo. La ficha tiene la
/// fecha, el neto total (que se reparte por participación), la tabla de socios con casilla y neto editable, el asiento propuesto y, al pie,
/// Descartar y Confirmar. El menú contextual del reparto elegido tiene Ver el asiento, Mayor de sus cuentas y Deshacer el reparto….
/// </summary>
public sealed class RepartoDividendosVM : ModeloVista, IPestanaTrabajo
{
    private readonly ContextoRepartoDividendos _ctx;
    private readonly IDialogosRepartoDividendos _dialogos;
    private readonly Action? _alCerrar;
    private object? _vista;
    private bool _ocupado;
    private EstadoVista _estado = EstadoVista.Cargando;
    private string _mensajeEstado = "";
    private FilaRepartoDividendosVM? _seleccion;
    private bool _fichaAbierta;
    private int? _idReparto;
    private DatosReparto? _datos;
    private string _fechaTexto = "";
    private string _netoTotalTexto = "";
    private string _motivo = "";
    private PropuestaDividendos? _propuesta;
    private string? _errorPropuesta;
    private int _version;
    private bool _cargandoFicha;
    private bool _ajustar = true;
    private bool _verImputados;
    private bool _imputarAnticipo;
    private OpcionSocioAnticipo _socioAnticipo = OpcionSocioAnticipo.Todos;
    private IReadOnlyList<OpcionSocioAnticipo> _opcionesAnticipo = [OpcionSocioAnticipo.Todos];
    private string _importeAnticipoTexto = "";

    public RepartoDividendosVM(ContextoRepartoDividendos ctx, IDialogosRepartoDividendos dialogos, Action? alCerrar = null)
    {
        _ctx = ctx;
        _dialogos = dialogos;
        _alCerrar = alCerrar;
        RefrescarCommand = new ComandoDelegado(() => _ = CargarAsync(_seleccion?.IdReparto));
        NuevoCommand = new ComandoDelegado(() => _ = NuevoAsync(), () => !_ocupado);
        RepartirCommand = new ComandoDelegado(Repartir, () => !_ocupado && _fichaAbierta && Socios.Any(s => s.Incluido));
        RecalcularCommand = new ComandoDelegado(() => _ = ProponerAsync(), () => !_ocupado && _fichaAbierta);
        ConfirmarCommand = new ComandoDelegado(() => _ = ConfirmarAsync(), () => !_ocupado && PorQueNoConfirmar is null);
        DescartarCommand = new ComandoDelegado(() => _ = DescartarAsync(), () => !_ocupado && _fichaAbierta);
        VerAsientoCommand = new ComandoDelegado(() => _ = VerAsientoAsync(),
            () => _seleccion?.Datos.IdAsientos is { Count: > 0 } ids && (_ctx.VerAsientos is not null || ids.Count == 1 && _ctx.VerAsiento is not null));
        MayorCommand = new ComandoDelegado(AbrirMayor, () => _ctx.AbrirMayor is not null && _seleccion is not null);
        DeshacerCommand = new ComandoDelegado(() => _ = DeshacerAsync(), () => !_ocupado && _seleccion is not null);
        GenerarActaCommand = new ComandoDelegado(() => { if (_seleccion is { } f) _ = GenerarActaAsync(f.IdReparto); },
            () => !_ocupado && _seleccion is not null && _ctx.Actas is not null && _ctx.HtmlAPdf is not null);
        AbrirActaCommand = new ComandoDelegado(AbrirActa, () => _seleccion?.ActaReparto.RutaVigente is not null && _ctx.AbrirFichero is not null);
        AdjuntarFirmadaCommand = new ComandoDelegado(() => { if (_seleccion is { } f) _ = AdjuntarFirmadaAsync(f.IdReparto); },
            () => !_ocupado && _seleccion is not null && _ctx.Actas is not null);
        DocumentosRepartoCommand = new ComandoDelegado(() => { if (_seleccion is { } f) _ctx.AbrirDocumentosReparto?.Invoke(f.IdReparto, f.Datos.Fecha); },
            () => _seleccion is not null && _ctx.AbrirDocumentosReparto is not null);
        AjustarCommand = new ComandoDelegado(() => AjustarAParticipacion = true, () => !_ocupado && _fichaAbierta);
    }

    // ---------- pestaña ----------
    public string Titulo => "Reparto de dividendos";
    public string Ayuda => $"Repartos de dividendos de {_ctx.RazonSocial} · {_ctx.Trabajo.Ejercicio}";
    public string Icono => "coin";
    public bool TieneCambios => false;
    public bool GuardadoFallido => false;
    public object Vista => _vista ??= new PantallaRepartoDividendos { DataContext = this };
    public IReadOnlyList<string> DescribirCambios() => [];
    public Task<bool> GuardarAsync() => Task.FromResult(true);
    public void Descartar() { }
    public void AlCerrar() => _alCerrar?.Invoke();

    // ---------- comandos ----------
    public ICommand RefrescarCommand { get; }
    public ICommand NuevoCommand { get; }
    public ICommand RepartirCommand { get; }
    public ICommand RecalcularCommand { get; }
    public ICommand ConfirmarCommand { get; }
    public ICommand DescartarCommand { get; }
    public ICommand VerAsientoCommand { get; }
    public ICommand MayorCommand { get; }
    public ICommand DeshacerCommand { get; }
    public ICommand GenerarActaCommand { get; }
    public ICommand AbrirActaCommand { get; }
    public ICommand AdjuntarFirmadaCommand { get; }
    public ICommand DocumentosRepartoCommand { get; }
    public ICommand AjustarCommand { get; }

    // ---------- lista ----------
    public string Subtitulo => $"{_ctx.RazonSocial} · {_ctx.Trabajo.Ejercicio}" + (_datos is { } d
        ? $" · retención {d.Configuracion.PorcentajeRetencion.ToString("0.##", Formatos.Cultura)} % · reservas {d.Configuracion.CuentaReservas}" : "");
    public EstadoVista Estado { get => _estado; private set => Fijar(ref _estado, value); }
    public string MensajeEstado { get => _mensajeEstado; private set => Fijar(ref _mensajeEstado, value); }
    public ObservableCollection<FilaRepartoDividendosVM> Repartos { get; } = [];
    public bool HayRepartos => Repartos.Count > 0;
    public bool Ocupado { get => _ocupado; private set { if (Fijar(ref _ocupado, value)) CommandManager.InvalidateRequerySuggested(); } }

    public FilaRepartoDividendosVM? Seleccion
    {
        get => _seleccion;
        set
        {
            if (!Fijar(ref _seleccion, value)) return;
            CommandManager.InvalidateRequerySuggested();
            if (value is not null) _ = AbrirFichaAsync(value.IdReparto);
        }
    }

    // ---------- ficha ----------
    public bool FichaAbierta { get => _fichaAbierta; private set { if (Fijar(ref _fichaAbierta, value)) Avisar(nameof(TextoSinFicha)); } }
    public bool EsCorreccion => _idReparto is not null;
    public string TextoSinFicha => HayRepartos
        ? "Elige un reparto de la lista para ver y corregir su ficha, o pulsa «Nuevo reparto…» para repartir dividendos."
        : "Aún no hay repartos de dividendos en este ejercicio. Pulsa «Nuevo reparto…»: propone como neto de cada socio lo que ya tiene pagado a cuenta en su 526.";
    public string TituloFicha => _idReparto is int id ? $"Reparto {id} · corregir (regenera su asiento sin duplicarlo)" : "Nuevo reparto de dividendos";
    public ObservableCollection<SocioRepartoVM> Socios { get; } = [];
    public bool SinSocios => _fichaAbierta && Socios.Count == 0;

    // ---------- pagos a cuenta (contabilidad/procesos/aplicacion-resultado 2026-12-04 10:05) ----------
    public ObservableCollection<FilaPagoACuentaVM> Pagos { get; } = [];
    public bool HayPagos => Pagos.Count > 0;
    public bool HayPagosOImputados => (_datos?.Pagos.Count ?? 0) > 0;
    public string TextoSinPagos => (_datos?.Pagos.Count ?? 0) == 0
        ? "Ningún socio tiene pagos a cuenta en su 526 hasta la fecha del reparto."
        : "No quedan pagos a cuenta sin imputar: los cubrieron repartos anteriores. Marca «Ver también los ya imputados» para verlos.";
    /// <summary>Al corregir un reparto, sus propios apuntes no cuentan: los pagos «sin imputar» son los que imputa este reparto.</summary>
    public string TituloPagos => _idReparto is null ? "Pagos a cuenta sin imputar" : "Pagos a cuenta que imputa este reparto";
    public string AyudaTituloPagos => _idReparto is null
        ? "Apuntes al Debe de la 526 de cada socio hasta la fecha del reparto que ningún reparto ha cubierto aún; se cubren del más antiguo al más reciente"
        : "Apuntes al Debe de la 526 de cada socio hasta la fecha del reparto que no cubre ningún otro reparto: son los que este reparto da por pagados";
    public string ResumenPagos => _datos is null ? "" : string.Join(" · ", Socios.Where(s => s.Datos.Pagado > 0m).Select(s => $"{s.Nombre} {Formatos.Importe(s.Datos.Pagado)}")) is { Length: > 0 } r
        ? $"Sin imputar: {r}" : "";

    /// <summary>«Ver también los ya imputados»: los pagos que ya cubrió un reparto anterior, en gris, con lo que los cubrió.</summary>
    public bool VerImputados { get => _verImputados; set { if (Fijar(ref _verImputados, value)) CargarPagos(); } }

    private void CargarPagos()
    {
        Pagos.Clear();
        foreach (var p in (_datos?.Pagos ?? []).Where(p => _verImputados || !p.Imputado)) Pagos.Add(new FilaPagoACuentaVM(p));
        Avisar(nameof(HayPagos), nameof(HayPagosOImputados), nameof(TextoSinPagos), nameof(ResumenPagos), nameof(TituloPagos), nameof(AyudaTituloPagos));
    }

    /// <summary>Propuesta «Ajustar a la participación» (por defecto) o «Solo lo pagado».</summary>
    public bool AjustarAParticipacion
    {
        get => _ajustar;
        set
        {
            if (!Fijar(ref _ajustar, value)) return;
            Avisar(nameof(SoloLoPagado));
            AplicarModo();
        }
    }

    public bool SoloLoPagado { get => !_ajustar; set => AjustarAParticipacion = !value; }

    /// <summary>Pone el neto de los socios marcados según el modo: ajustado a la participación o igual a lo pagado (con el anticipo).</summary>
    private void AplicarModo()
    {
        if (!_fichaAbierta) return;
        var marcados = Socios.Where(s => s.Incluido).ToList();
        var netos = _ajustar
            ? CalculoDividendos.AjustarAParticipacion(marcados.Select(s => s.PagadoTotal).ToList(), marcados.Select(s => s.Datos.Participacion).ToList())
            : marcados.Select(s => s.PagadoTotal).ToList();
        _cargandoFicha = true;
        for (var i = 0; i < marcados.Count; i++) marcados[i].FijarNeto(netos[i]);
        _cargandoFicha = false;
        SociosCambiados();
    }

    /// <summary>Con «Solo lo pagado», aviso si los netos no guardan la participación (con «Ajustar a la participación» para corregirlo).</summary>
    public string? AvisoParticipacion
    {
        get
        {
            var marcados = Socios.Where(s => s.Incluido && s.NetoValido && s.Neto > 0m).ToList();
            if (_ajustar || marcados.Count < 2 || CalculoDividendos.GuardaLaParticipacion(marcados.Select(s => s.Neto).ToList(), marcados.Select(s => s.Datos.Participacion).ToList()))
                return null;
            return "Lo pagado no guarda la participación de los socios: " +
                string.Join(", ", marcados.Select(s => $"{s.Nombre} {s.Participacion} cobra {Formatos.Importe(s.Neto)}")) +
                ". Si el reparto debe respetar el %, pulsa «Ajustar a la participación»: lo que falte a cada socio quedará pendiente de pago en su 526.";
        }
    }

    // ---------- anticipo de la cuenta de anticipos (Q2) ----------
    public bool HayAnticipo => _datos?.Anticipo is not null;
    public string TextoAnticipo => _datos?.Anticipo is { } a ? $"Imputar también el anticipo de la {a.Cuenta}" + (a.Nombre.Length > 0 ? $" {a.Nombre}" : "") : "";
    public string SaldoAnticipo => _datos?.Anticipo is { } a ? $"(saldo deudor {Formatos.Importe(a.Saldo)} a la fecha)" : "";
    public string AyudaAnticipo => _datos?.Anticipo is { } a
        ? $"La {a.Cuenta} es la cuenta de anticipos de dividendos del ejercicio y tiene {Formatos.Importe(a.Saldo)} a la fecha del reparto. Imputarlo añade al asiento la 526 de cada socio al Debe por su parte y la {a.Cuenta} al Haber por el total; la parte de cada socio cuenta como pagado suyo."
        : "";
    public bool ImputarAnticipo
    {
        get => _imputarAnticipo;
        set { if (Fijar(ref _imputarAnticipo, value)) AnticipoCambiado(); }
    }
    /// <summary>«Todos, por participación» (la primera y la de por defecto) y los socios que pueden entrar en el reparto. La lista se crea al abrir la ficha.</summary>
    public IReadOnlyList<OpcionSocioAnticipo> SociosAnticipo => _opcionesAnticipo;

    /// <summary>
    /// A quién se imputa el anticipo. El desplegable no puede dejarlo vacío: si al cambiar la lista WPF manda null (el elegido ya no está), se ignora y se
    /// queda el que había.
    /// </summary>
    public OpcionSocioAnticipo SocioAnticipo
    {
        get => _socioAnticipo;
        set { if (value is not null && Fijar(ref _socioAnticipo, value) && _imputarAnticipo) AnticipoCambiado(); }
    }

    public string AyudaSocioAnticipo => "A quién se imputa el anticipo: «Todos, por participación» lo reparte entre los socios marcados por su % (resto mayor al céntimo); " +
        "un socio lo lleva entero. La parte de cada uno va al Debe de su 526 y cuenta como pagado suyo";

    private bool AnticipoPorParticipacion => _imputarAnticipo && _socioAnticipo.IdSocio is null;
    public string ImporteAnticipoTexto
    {
        get => _importeAnticipoTexto;
        set { if (Fijar(ref _importeAnticipoTexto, value ?? "") && _imputarAnticipo) AnticipoCambiado(); }
    }

    /// <summary>Lo que se imputa del anticipo a un socio: todo si es el elegido; con «Todos, por participación», su parte entre los marcados; si no, cero.</summary>
    internal decimal AnticipoDe(int idSocio) =>
        Anticipo() is { Importe: > 0m } a
            ? CalculoDividendos.PartesAnticipo(a, Socios.Where(s => s.Incluido).Select(s => (s.IdSocio, s.Datos.Participacion)).ToList()).GetValueOrDefault(idSocio)
            : 0m;

    private AnticipoDividendos? Anticipo() =>
        _imputarAnticipo && _datos?.Anticipo is { } a && Formatos.LeerImporte(_importeAnticipoTexto, out var v) ? new AnticipoDividendos(a.Cuenta, _socioAnticipo.IdSocio, v) : null;

    private void AnticipoCambiado()
    {
        foreach (var s in Socios) s.AvisarPagado();
        if (_cargandoFicha) return;
        if (_ajustar) AplicarModo(); else SociosCambiados();
    }

    public string FechaTexto
    {
        get => _fechaTexto;
        set { if (Fijar(ref _fechaTexto, value ?? "")) Avisar(nameof(PorQueNoConfirmar)); }
    }

    public string AyudaFecha => $"Fecha del reparto y de su asiento, dentro de {_ctx.Trabajo.Ejercicio} (dd/mm/aaaa). Al cambiarla, pulsa Intro: el neto propuesto de cada socio es lo que tiene pagado en su 526 hasta ese día";

    public string NetoTotalTexto { get => _netoTotalTexto; set => Fijar(ref _netoTotalTexto, value ?? ""); }

    public string Motivo { get => _motivo; set { if (Fijar(ref _motivo, value ?? "")) Avisar(nameof(PorQueNoConfirmar)); } }

    public PropuestaDividendos? Propuesta
    {
        get => _propuesta;
        private set
        {
            _propuesta = value;
            foreach (var s in Socios) s.FijarResultado(value?.Socios.FirstOrDefault(r => r.IdSocio == s.IdSocio));
            Avisar(nameof(Propuesta), nameof(Lineas), nameof(LineasAsiento), nameof(TituloTotales), nameof(Avisos), nameof(HayAvisos), nameof(TotalDebe), nameof(TotalHaber), nameof(Resumen), nameof(PorQueNoConfirmar), nameof(AvisoParticipacion));
            CommandManager.InvalidateRequerySuggested();
        }
    }

    public string? ErrorPropuesta { get => _errorPropuesta; private set { Fijar(ref _errorPropuesta, value); Avisar(nameof(HayErrorPropuesta), nameof(PorQueNoConfirmar)); } }
    public bool HayErrorPropuesta => _errorPropuesta is not null;

    /// <summary>
    /// El asiento propuesto agrupado por socio (2026-12-04 18:10): por cada asiento, una fila de título («Asiento 1 de 2 · Reparto de dividendos
    /// 04/12/2026 Socia Uno»), sus líneas y su total; los totales generales van al pie.
    /// </summary>
    public IReadOnlyList<FilaLineaDividendosVM> Lineas
    {
        get
        {
            if (_propuesta is not { } p) return [];
            var r = new List<FilaLineaDividendosVM>();
            for (var i = 0; i < p.Asientos.Count; i++)
            {
                var a = p.Asientos[i];
                r.Add(new("", $"Asiento {i + 1} de {p.Asientos.Count} · {a.Descripcion}", "", "", TipoFilaDividendos.Cabecera));
                r.AddRange(a.Lineas.Select(l => new FilaLineaDividendosVM(l.Cuenta, l.Concepto, Formatos.ImporteOVacio(l.Debe), Formatos.ImporteOVacio(l.Haber))));
                r.Add(new("", $"Total del asiento de {a.Socio}", Formatos.Importe(a.TotalDebe), Formatos.Importe(a.TotalHaber), TipoFilaDividendos.Total));
            }
            return r;
        }
    }

    /// <summary>Solo las líneas de los asientos propuestos, sin títulos ni totales.</summary>
    public IReadOnlyList<FilaLineaDividendosVM> LineasAsiento => Lineas.Where(l => l.EsLinea).ToList();

    public string TituloTotales => _propuesta is { Asientos.Count: > 1 } p ? $"Total de los {p.Asientos.Count} asientos ·  Debe" : "Total Debe";
    public IReadOnlyList<string> Avisos => _propuesta?.Avisos ?? [];
    public bool HayAvisos => Avisos.Count > 0;
    public string TotalDebe => _propuesta is null ? "" : Formatos.Importe(_propuesta.TotalDebe);
    public string TotalHaber => _propuesta is null ? "" : Formatos.Importe(_propuesta.TotalHaber);
    public string Resumen => _propuesta is not { } p || p.Socios.Count == 0 ? "" :
        $"Neto {Formatos.Importe(p.Neto)} · retención {p.PorcentajeRetencion.ToString("0.##", Formatos.Cultura)} % {Formatos.Importe(p.Retencion)} · bruto {Formatos.Importe(p.Bruto)} de la {p.CuentaReservas}" +
        (p.PagadoACuenta > 0m ? $" · pagado a cuenta {Formatos.Importe(p.PagadoACuenta)} · pendiente de pagar {Formatos.Importe(p.Pendiente)}" : "");

    public string TextoConfirmar => EsCorreccion ? "Corregir el reparto" : "Confirmar el reparto";

    /// <summary>Por qué no se puede confirmar ahora (null: se puede).</summary>
    public string? PorQueNoConfirmar =>
        !_fichaAbierta ? "Pulsa «Nuevo reparto…» o elige un reparto de la lista."
        : LeerFecha() is null ? $"Escribe la fecha del reparto (dd/mm/aaaa, dentro de {_ctx.Trabajo.Ejercicio})."
        : Socios.Any(s => s.Incluido && !s.NetoValido) ? "Hay un neto que no es un importe válido: escríbelo como 1.234,56."
        : _imputarAnticipo && _socioAnticipo.IdSocio is int ia0 && Socios.All(s => s.IdSocio != ia0 || !s.Incluido)
            ? $"El socio del anticipo ({_socioAnticipo.Nombre}) no está marcado: márcalo, elige otro o «{OpcionSocioAnticipo.TextoTodos}», o quita la marca del anticipo."
        : _imputarAnticipo && !(Formatos.LeerImporte(_importeAnticipoTexto, out var ia) && ia > 0m) ? "Escribe el importe del anticipo que se imputa (como 1.234,56)."
        : _errorPropuesta is { } e ? e
        : _propuesta is null ? "Calculando la propuesta…"
        : _propuesta.Socios.Count == 0 ? "Marca algún socio y escribe su neto."
        : _propuesta.Fecha != LeerFecha() ? "Has cambiado la fecha: pulsa Intro o «Volver a calcular»."
        : EsCorreccion && string.IsNullOrWhiteSpace(_motivo) ? "Escribe el motivo de la corrección." : null;

    private DateTime? LeerFecha()
    {
        var t = (_fechaTexto ?? "").Trim();
        string[] formatos = ["d/M/yyyy", "dd/MM/yyyy", "d/M/yy", "d-M-yyyy", "ddMMyyyy"];
        return DateTime.TryParseExact(t, formatos, Formatos.Cultura, DateTimeStyles.None, out var f) && f.Year == _ctx.Trabajo.Ejercicio ? f.Date : null;
    }

    // ---------- carga ----------
    public async Task CargarAsync(int? elegir = null)
    {
        try
        {
            if (Repartos.Count == 0) Estado = EstadoVista.Cargando;
            var lista = await _ctx.Servicio.RepartosAsync(_ctx.Trabajo);
            var actas = _ctx.Actas is { } servicioActas ? await servicioActas.ActasAsync(_ctx.Trabajo) : new Dictionary<int, ActaReparto>();
            Repartos.Clear();
            foreach (var r in lista) Repartos.Add(new FilaRepartoDividendosVM(r, actas.TryGetValue(r.IdReparto, out var a) ? a : null));
            Avisar(nameof(HayRepartos), nameof(TextoSinFicha));
            Estado = EstadoVista.Contenido;
            _seleccion = null;
            Avisar(nameof(Seleccion));
            if (elegir is int id && Repartos.FirstOrDefault(r => r.IdReparto == id) is { } fila) Seleccion = fila;
            else if (!_fichaAbierta || _idReparto is not null) CerrarFicha();
            if (_datos is null) { _datos = await _ctx.Servicio.DatosAsync(_ctx.Trabajo, _ctx.Servicio.FechaPropuesta(_ctx.Trabajo)); Avisar(nameof(Subtitulo)); }
        }
        catch (Exception ex)
        {
            Estado = EstadoVista.Error;
            MensajeEstado = FallosLectura.Leer(ex, "leer los repartos de dividendos");
        }
    }

    /// <summary>«Nuevo reparto…»: ficha vacía con la fecha de hoy y, como neto de cada socio, lo que tiene pagado en su 526.</summary>
    public async Task NuevoAsync()
    {
        _seleccion = null;
        Avisar(nameof(Seleccion));
        CommandManager.InvalidateRequerySuggested();
        await AbrirFichaAsync(null);
    }

    private void CerrarFicha()
    {
        _idReparto = null;
        _datos = _datos is null ? null : _datos with { Socios = [] };
        Socios.Clear();
        FichaAbierta = false;
        Propuesta = null;
        ErrorPropuesta = null;
        _motivo = "";
        Avisar(nameof(Motivo), nameof(SinSocios), nameof(EsCorreccion), nameof(TituloFicha), nameof(TextoConfirmar), nameof(PorQueNoConfirmar));
    }

    private async Task AbrirFichaAsync(int? idReparto, DateTime? fecha = null)
    {
        Ocupado = true;
        _cargandoFicha = true;
        try
        {
            var guardado = idReparto is int id ? Repartos.FirstOrDefault(r => r.IdReparto == id)?.Datos : null;
            var dia = fecha ?? guardado?.Fecha ?? _ctx.Servicio.FechaPropuesta(_ctx.Trabajo);
            _datos = await _ctx.Servicio.DatosAsync(_ctx.Trabajo, dia, idReparto);
            _idReparto = idReparto;
            _fechaTexto = Formatos.Fecha(dia);
            if (fecha is null) _motivo = "";
            Socios.Clear();
            foreach (var s in _datos.Socios) Socios.Add(new SocioRepartoVM(this, s));
            // Anticipo: al corregir, el que se imputó; en uno nuevo, sin marcar, con el saldo y «Todos, por participación».
            var anticipoGuardado = guardado?.Anticipo;
            _imputarAnticipo = anticipoGuardado is not null && _datos.Anticipo is not null;
            _opcionesAnticipo = [OpcionSocioAnticipo.Todos, .. Socios.Where(s => s.Elegible).Select(s => new OpcionSocioAnticipo(s.IdSocio, s.Nombre))];
            _socioAnticipo = _opcionesAnticipo.FirstOrDefault(o => o.IdSocio is not null && o.IdSocio == anticipoGuardado?.IdSocio) ?? OpcionSocioAnticipo.Todos;
            _importeAnticipoTexto = anticipoGuardado is { } ag ? Formatos.Numero(ag.Importe) : _datos.Anticipo is { } ad ? Formatos.Numero(ad.Saldo) : "";
            if (fecha is null) _ajustar = guardado is null || guardado.Socios.Count < 2 ||
                CalculoDividendos.GuardaLaParticipacion(guardado.Socios.Select(s => s.Neto).ToList(), guardado.Socios.Select(s => s.Participacion ?? 0m).ToList());
            foreach (var s in Socios) s.AvisarPagado();
            if (fecha is not null && guardado is null)
            {
                // Otra fecha: vuelve a proponer con lo pagado hasta ese día, según el modo.
                FichaAbierta = true;
                AplicarModoSinProponer();
            }
            CargarPagos();
            _netoTotalTexto = Formatos.Numero(Socios.Where(s => s.Incluido).Sum(s => s.Neto));
            FichaAbierta = true;
            Avisar(nameof(FechaTexto), nameof(NetoTotalTexto), nameof(Motivo), nameof(SinSocios), nameof(EsCorreccion), nameof(TituloFicha), nameof(TextoConfirmar), nameof(Subtitulo),
                nameof(AjustarAParticipacion), nameof(SoloLoPagado), nameof(HayAnticipo), nameof(TextoAnticipo), nameof(SaldoAnticipo), nameof(AyudaAnticipo), nameof(ImputarAnticipo),
                nameof(SociosAnticipo), nameof(SocioAnticipo), nameof(ImporteAnticipoTexto), nameof(AvisoParticipacion));
        }
        catch (Exception ex)
        {
            _dialogos.MostrarErrores("No he podido abrir el reparto", [FallosLectura.Grabar(ex, "Dividendos.Abrir", "No he podido leer los datos del reparto de dividendos.", "Pulsa Actualizar (F5) y vuelve a abrirlo. Si se repite, pulsa «Copiar» en este aviso y pásaselo a quien te da soporte.")]);
            return;
        }
        finally
        {
            _cargandoFicha = false;
            Ocupado = false;
        }
        await ProponerAsync();
    }

    private void AplicarModoSinProponer()
    {
        var marcados = Socios.Where(s => s.Incluido).ToList();
        var netos = _ajustar
            ? CalculoDividendos.AjustarAParticipacion(marcados.Select(s => s.PagadoTotal).ToList(), marcados.Select(s => s.Datos.Participacion).ToList())
            : marcados.Select(s => s.PagadoTotal).ToList();
        for (var i = 0; i < marcados.Count; i++) marcados[i].FijarNeto(netos[i]);
    }

    internal void SociosCambiados(bool inclusion = false)
    {
        if (_cargandoFicha) return;
        // Al marcar o desmarcar un socio con «Ajustar a la participación», se vuelve a ajustar entre los marcados; con el anticipo por participación,
        // cambia la parte de cada socio y su neto se vuelve a proponer también con «Solo lo pagado».
        if (inclusion) foreach (var s in Socios) s.AvisarPagado();
        if (inclusion && (_ajustar || AnticipoPorParticipacion)) { AplicarModo(); return; }
        Avisar(nameof(AvisoParticipacion), nameof(ResumenPagos));
        _netoTotalTexto = Formatos.Numero(Socios.Where(s => s.Incluido).Sum(s => s.Neto));
        Avisar(nameof(NetoTotalTexto), nameof(PorQueNoConfirmar));
        CommandManager.InvalidateRequerySuggested();
        _ = ProponerAsync();
    }

    /// <summary>Reparte el neto total entre los socios marcados según su participación (resto mayor al céntimo).</summary>
    private void Repartir()
    {
        if (!Formatos.LeerImporte(_netoTotalTexto, out var total) || total < 0m)
        {
            _dialogos.Error("Neto total no válido", "Escribe el neto total que perciben los socios entre todos, como 100.000,00, y vuelve a pulsar «Repartir».");
            return;
        }
        var marcados = Socios.Where(s => s.Incluido).ToList();
        var partes = CalculoDividendos.Repartir(total, marcados.Select(s => s.Datos.Participacion).ToList());
        _cargandoFicha = true;
        for (var i = 0; i < marcados.Count; i++) marcados[i].FijarNeto(partes[i]);
        _cargandoFicha = false;
        SociosCambiados();
    }

    /// <summary>Calcula la propuesta con los netos de los socios marcados. Si la fecha ha cambiado, vuelve a leer lo pagado de cada socio.</summary>
    public async Task ProponerAsync()
    {
        if (!_fichaAbierta) return;
        var version = ++_version;
        ErrorPropuesta = null;
        if (LeerFecha() is not DateTime fecha) { Propuesta = null; ErrorPropuesta = $"La fecha no es válida o no es de {_ctx.Trabajo.Ejercicio}: escríbela como dd/mm/aaaa."; return; }
        if (_datos is not null && _datos.Fecha != fecha && !_cargandoFicha)
        {
            await AbrirFichaAsync(_idReparto, fecha);
            return;
        }
        if (Socios.Any(s => s.Incluido && !s.NetoValido)) { Propuesta = null; return; }
        var netos = Socios.Where(s => s.Incluido && s.Neto != 0m).Select(s => new NetoSocio(s.IdSocio, s.Neto)).ToList();
        if (netos.Count == 0) { Propuesta = null; ErrorPropuesta = Socios.Count == 0 ? SinSociosTexto : "Marca algún socio y escribe su neto (o un neto total y «Repartir»)."; return; }
        try
        {
            var r = await _ctx.Servicio.ProponerAsync(_ctx.Trabajo, fecha, netos, _idReparto, anticipo: Anticipo());
            if (version != _version) return;
            if (!r.EsCorrecto) { Propuesta = null; ErrorPropuesta = r.Error!.TextoOperador(); return; }
            Propuesta = r.Valor;
        }
        catch (Exception ex)
        {
            if (version == _version) ErrorPropuesta = FallosLectura.Leer(ex, "calcular la propuesta");
        }
    }

    public string SinSociosTexto => "La sociedad no tiene socios activos. Dales el rol Socio en su ficha de Terceros (pestaña Roles), con su participación, y vuelve a pulsar «Nuevo reparto…».";

    private async Task ConfirmarAsync()
    {
        if (_propuesta is not { } p || LeerFecha() is not DateTime fecha) return;
        var detalles = new List<string> { Resumen };
        detalles.AddRange(p.Avisos);
        if (_dialogos.Preguntar(TextoConfirmar, $"Se graba{(p.Asientos.Count == 1 ? "" : "n")} {Formatos.Plural(p.Asientos.Count, "asiento", "asientos")} del {Formatos.Fecha(p.Fecha)}, uno por socio, " +
                $"con {Formatos.Plural(p.Lineas.Count, "línea", "líneas")} en total, tal como se ve en la propuesta." +
                (EsCorreccion ? " Sustituye todos los asientos actuales del reparto." : ""), detalles,
                new OpcionMensaje(TextoConfirmar, "Graba los asientos del reparto, uno por socio", Principal: true), new OpcionMensaje("Cancelar", "No graba nada", Cancelar: true)) != 0)
            return;
        Ocupado = true;
        int? elegir = _idReparto;
        try
        {
            var netos = p.Socios.Select(s => new NetoSocio(s.IdSocio, s.Neto)).ToList();
            var r = await _ctx.Servicio.ConfirmarAsync(_ctx.Trabajo, fecha, netos, _idReparto, string.IsNullOrWhiteSpace(_motivo) ? null : _motivo.Trim(), _ctx.Actor, p, anticipo: p.Anticipo);
            if (!r.EsCorrecto)
            {
                _dialogos.MostrarErrores("No se ha grabado el reparto", r.Errores);
                return;
            }
            var c = r.Valor;
            elegir = c.IdReparto;
            _ctx.Avisar($"Reparto de dividendos {c.IdReparto} grabado: {(c.IdAsientos.Count == 1 ? "asiento" : "asientos")} " +
                $"{string.Join(", ", c.IdAsientos.Select(n => n.ToString("#,##0", Formatos.Cultura)))}, bruto {Formatos.Importe(p.Bruto)}." +
                (c.CuentasCreadas.Count > 0 ? $" Cuentas creadas: {string.Join(", ", c.CuentasCreadas)}." : ""));
        }
        catch (Exception ex)
        {
            _dialogos.MostrarErrores("No se ha grabado el reparto", [FallosLectura.Grabar(ex, "Dividendos.Grabar", "No he podido grabar el reparto de dividendos y sus asientos.")]);
            return;
        }
        finally { Ocupado = false; }
        await CargarAsync(elegir);
        if (elegir is int nuevo && _ctx.Actas is not null && _ctx.HtmlAPdf is not null
            && _dialogos.Preguntar("Acta del reparto", "¿Genero ahora el acta de la junta que aprueba este reparto?",
                ["Es un PDF con los socios, el administrador, el acuerdo con su importe en letras y las firmas. También puedes generarla después con clic derecho sobre el reparto › «Generar el acta…»."],
                new OpcionMensaje("Generar el acta", "Pide la hora de la junta y abre el PDF", Principal: true), new OpcionMensaje("Ahora no", "No genera nada", Cancelar: true)) == 0)
            await GenerarActaAsync(nuevo);
    }

    /// <summary>
    /// Acta de la junta que aprueba un reparto (contabilidad/procesos/aplicacion-resultado 2026-11-17): pide la hora, avisa de lo que falta en las
    /// fichas, genera el PDF en la carpeta de documentos de la empresa (&lt;ejercicio&gt;\Actas) y lo abre.
    /// </summary>
    public async Task GenerarActaAsync(int idReparto)
    {
        if (_ctx.Actas is not { } actas || _ctx.HtmlAPdf is not { } aPdf) return;
        var hora = _dialogos.PedirHora("Acta del reparto de dividendos", "Hora a la que se reúne la junta, como sale en el acta (hh:mm).", "11:00");
        if (hora is null) return;
        if (!ActaDividendos.HoraValida(hora)) { _dialogos.Error("No se ha generado el acta", $"La hora «{hora}» no es válida: escríbela como hh:mm, por ejemplo 11:00."); return; }
        Ocupado = true;
        try
        {
            var r = await actas.DatosAsync(_ctx.Trabajo, idReparto, hora);
            if (!r.EsCorrecto) { _dialogos.MostrarErrores("No se ha generado el acta", r.Errores); return; }
            var datos = r.Valor;
            if (datos.Avisos.Count > 0 && _dialogos.Preguntar("Acta del reparto de dividendos", "Faltan datos en las fichas para que el acta salga completa:", datos.Avisos,
                    new OpcionMensaje("Generar igualmente", "Genera el acta con lo que hay", Principal: true), new OpcionMensaje("Cancelar", "Completa antes las fichas", Cancelar: true)) != 0)
                return;
            var html = ActaDividendos.Html(datos);
            var pdf = await Task.Run(() => aPdf(html));
            var ruta = await actas.GuardarAsync(_ctx.Trabajo, datos, pdf, _ctx.Actor.ToString());
            _ctx.Avisar($"Acta del reparto guardada en {ruta}, vinculada al reparto. Cuando esté firmada, adjúntala con clic derecho › «Adjuntar el acta firmada…».");
            _ctx.AbrirFichero?.Invoke(ruta);
        }
        catch (Exception ex)
        {
            _dialogos.MostrarErrores("No se ha generado el acta", [FallosLectura.ErrorFichero(ex, "Dividendos.Acta", "No he podido generar o guardar el PDF del acta del reparto.", "vuelve a generarla")]);
        }
        finally { Ocupado = false; }
        await RefrescarActasAsync();
    }

    /// <summary>Vuelve a leer el estado del acta de cada reparto de la lista, sin cerrar la ficha abierta.</summary>
    private async Task RefrescarActasAsync()
    {
        if (_ctx.Actas is not { } actas) return;
        try
        {
            var estados = await actas.ActasAsync(_ctx.Trabajo);
            var elegido = _seleccion?.IdReparto;
            for (var i = 0; i < Repartos.Count; i++)
                Repartos[i] = new FilaRepartoDividendosVM(Repartos[i].Datos, estados.TryGetValue(Repartos[i].IdReparto, out var a) ? a : null);
            _seleccion = Repartos.FirstOrDefault(r => r.IdReparto == elegido);
            Avisar(nameof(Seleccion));
            CommandManager.InvalidateRequerySuggested();
        }
        catch (Exception ex)
        {
            _ctx.Avisar(FallosLectura.Leer(ex, "leer el estado de las actas"));
        }
    }

    /// <summary>«Abrir el acta»: abre la versión vigente del acta del reparto elegido (la firmada si ya se adjuntó).</summary>
    private void AbrirActa()
    {
        if (_seleccion?.ActaReparto.RutaVigente is not { } ruta) return;
        if (!File.Exists(ruta))
        {
            _dialogos.Error("No encuentro el acta", $"El acta del reparto debería estar en {ruta}, pero no está (se ha movido o la carpeta de documentos no está disponible). " +
                "Comprueba la carpeta en Datos maestros › Documentos, o vuelve a generarla con «Generar el acta…».");
            return;
        }
        _ctx.AbrirFichero?.Invoke(ruta);
    }

    /// <summary>
    /// «Adjuntar el acta firmada…» (contabilidad/procesos/aplicacion-resultado 2026-12-04 10:05 Q4): elige el PDF escaneado y lo guarda como versión
    /// «Firmada» del acta del reparto (si no tenía acta, la crea).
    /// </summary>
    public async Task AdjuntarFirmadaAsync(int idReparto, string? ruta = null)
    {
        if (_ctx.Actas is not { } actas) return;
        ruta ??= _dialogos.ElegirPdf("Acta firmada del reparto de dividendos");
        if (string.IsNullOrWhiteSpace(ruta)) return;
        Ocupado = true;
        try
        {
            var r = await actas.AdjuntarFirmadaAsync(_ctx.Trabajo, idReparto, ruta, _ctx.Actor.ToString());
            if (!r.EsCorrecto) { _dialogos.MostrarErrores("No se ha adjuntado el acta firmada", r.Errores); return; }
            _ctx.Avisar($"Acta firmada del reparto {idReparto} guardada en {r.Valor} como versión «Firmada».");
        }
        catch (Exception ex)
        {
            _dialogos.MostrarErrores("No se ha adjuntado el acta firmada", [FallosLectura.ErrorFichero(ex, "Dividendos.ActaFirmada", "No he podido guardar el acta firmada en la carpeta de documentos.", "vuelve a adjuntarla")]);
        }
        finally { Ocupado = false; }
        await RefrescarActasAsync();
    }

    private async Task DescartarAsync()
    {
        if (_idReparto is int id) await AbrirFichaAsync(id);
        else CerrarFicha();
    }

    private async Task DeshacerAsync()
    {
        if (_seleccion is not { } fila) return;
        var motivo = _dialogos.PedirMotivo($"Deshacer el reparto del {fila.Fecha}",
            $"Se borra su asiento (bruto {fila.Bruto} de reservas y retención {fila.Retencion}) y el reparto. Los pagos a los socios no se tocan: vuelven a quedar como pagos a cuenta en su 526." +
            (fila.ActaReparto.IdDocumento is not null ? " Su acta no se borra: deja de estar vinculada al reparto y sigue en Documentos, vinculada al ejercicio." : ""));
        if (string.IsNullOrWhiteSpace(motivo)) return;
        Ocupado = true;
        try
        {
            var r = await _ctx.Servicio.DeshacerAsync(_ctx.Trabajo, fila.IdReparto, motivo, _ctx.Actor);
            if (!r.EsCorrecto) { _dialogos.MostrarErrores("No se ha deshecho el reparto", r.Errores); return; }
            _ctx.Avisar($"Deshecho el reparto de dividendos del {fila.Fecha}.");
        }
        catch (Exception ex)
        {
            _dialogos.MostrarErrores("No se ha deshecho el reparto", [FallosLectura.Grabar(ex, "Dividendos.Deshacer", "No he podido deshacer el reparto de dividendos (borrar sus asientos).")]);
        }
        finally { Ocupado = false; }
        CerrarFicha();
        await CargarAsync();
    }

    private async Task VerAsientoAsync()
    {
        if (_seleccion?.Datos.IdAsientos is not { Count: > 0 } ids) return;
        // Un asiento: su ficha; varios (uno por socio): el Diario con solo esos asientos a la vista.
        if (ids.Count == 1 && _ctx.VerAsiento is { } ver) await ver(ids[0]);
        else if (_ctx.VerAsientos is { } todos) await todos(ids);
    }

    private void AbrirMayor()
    {
        if (_seleccion is not { } f) return;
        var cuentas = new[] { f.Datos.CuentaReservas }.Concat(f.Datos.Socios.SelectMany(s => new[] { s.CuentaDividendos, s.CuentaRetencion })).Distinct().ToList();
        _ctx.AbrirMayor?.Invoke(cuentas);
    }
}
