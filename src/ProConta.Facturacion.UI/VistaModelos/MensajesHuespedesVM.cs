using System.Collections.ObjectModel;
using System.Windows.Input;
using ProConta.Facturacion.Ventas;
using ProConta.UI.Base.Comandos;
using ProConta.UI.Base.Controles;
using ProConta.UI.Base.Formato;
using ProConta.UI.Base.Modelos;

namespace ProConta.Facturacion.UI.VistaModelos;

/// <summary>Lo que pinta la vista previa de un mensaje: el cuerpo con marcas y los datos fijos del piso.</summary>
public sealed record VistaPreviaMensaje(string Cuerpo, IReadOnlyDictionary<string, string> Datos);

/// <summary>Un piso con plantillas propias en Avaibook.</summary>
public sealed record PisoMensajeVM(int IdActivo, string Nombre)
{
    public override string ToString() => Nombre;
}

/// <summary>
/// Lo que la pestaña «Mensajes» necesita de la pantalla que la aloja: el servicio, si el operador puede cambiar, la sociedad, los pisos con plantilla
/// propia, el operador y cómo avisar, copiar, abrir una web y enseñar un aviso.
/// </summary>
public sealed record ContextoMensajesHuespedes(
    Func<ServicioMensajesHuespedes?> Servicio,
    Func<bool> PuedeEditar,
    string IdSociedad,
    Func<IReadOnlyList<PisoMensajeVM>> Pisos,
    string Operador,
    Action<string> Avisar,
    Func<string, bool> Copiar,
    Action<string> AbrirWeb,
    Action<string, string, IReadOnlyList<string>> Informar)
{
    /// <summary>Pregunta antes de algo que se pierde (título, mensaje, texto del botón); sin ella, se hace sin preguntar.</summary>
    public Func<string, string, string, bool> Confirmar { get; init; } = (_, _, _) => true;
}

/// <summary>Textos y tono de cada estado de pegado («ok» verde, «av» ámbar, «ro» rojo, «gr» gris).</summary>
internal static class EstadosMensaje
{
    public static string Tono(EstadoPegadoMensaje e) => e switch
    {
        EstadoPegadoMensaje.AlDia => "ok", EstadoPegadoMensaje.Cambiado => "av", EstadoPegadoMensaje.SinTraducir => "ro", _ => "gr",
    };

    public static string Texto(EstadoPegadoMensaje e) => e switch
    {
        EstadoPegadoMensaje.AlDia => "Pegado en Avaibook y al día",
        EstadoPegadoMensaje.Cambiado => "El texto ha cambiado desde que se pegó en Avaibook",
        EstadoPegadoMensaje.SinTraducir => "Sin traducir",
        _ => "Sin pegar en Avaibook",
    };
}

/// <summary>Un mensaje de la secuencia en la lista de la izquierda.</summary>
public sealed class FilaMensajeVM(MensajeHuesped datos) : ModeloVista
{
    private string _cuenta = "";
    private string _tonoCuenta = "gr";

    public MensajeHuesped Datos { get; } = datos;
    public string Numero => Datos.Codigo;
    public string Titulo => Datos.Titulo;
    public string Cuando => Datos.Cuando;
    public bool DeAvaibook => Datos.DeAvaibook;
    public bool EsDatos => Datos.Codigo == CatalogoMensajesHuespedes.CodigoDatos;
    public string Envia => EsDatos ? "Datos" : Datos.DeAvaibook ? "Avaibook" : "ProContaVF";
    public string TonoEnvia => EsDatos ? "gr" : Datos.DeAvaibook ? "ok" : "av";
    public string AyudaEnvia => EsDatos ? "No es un mensaje: son los datos fijos de cada piso que se insertan solos en los mensajes"
        : Datos.DeAvaibook
        ? "Plantilla automática de Avaibook: sale desde su nube, en el idioma del huésped"
        : "Lo envía ProContaVF por el chat de la reserva en Avaibook y por WhatsApp";

    /// <summary>«3 de 10» plantillas pegadas y al día, o «sale solo» en los que envía el programa.</summary>
    public string Cuenta { get => _cuenta; private set => Fijar(ref _cuenta, value); }
    public string TonoCuenta { get => _tonoCuenta; private set => Fijar(ref _tonoCuenta, value); }
    public string AyudaCuenta => EsDatos ? "Datos rellenados, de los posibles (pisos × datos)" : Datos.DeAvaibook ? "Plantillas de este mensaje pegadas en Avaibook y al día, de las posibles (pisos × idiomas)" : "Lo envía el programa: no hay nada que pegar";

    internal void ContarDatos(int rellenos, int total)
    {
        Cuenta = $"{rellenos} de {total}";
        TonoCuenta = total > 0 && rellenos == total ? "ok" : "gr";
    }

    internal void Contar(IReadOnlyList<EstadoPegadoMensaje> estados)
    {
        if (!Datos.DeAvaibook) { Cuenta = "sale solo"; TonoCuenta = ""; return; }
        var ok = estados.Count(e => e == EstadoPegadoMensaje.AlDia);
        Cuenta = $"{ok} de {estados.Count}";
        TonoCuenta = estados.Count > 0 && ok == estados.Count ? "ok" : estados.Any(e => e == EstadoPegadoMensaje.Cambiado) ? "av" : "gr";
    }
}

/// <summary>Un idioma del mensaje elegido, con el punto de su estado para el piso elegido.</summary>
public sealed class IdiomaMensajeVM(string codigo, string nombre) : ModeloVista
{
    private EstadoPegadoMensaje _estado = EstadoPegadoMensaje.SinPegar;
    private bool _elegido;

    public string Codigo { get; } = codigo;
    public string Nombre { get; } = nombre;
    public bool Elegido { get => _elegido; internal set => Fijar(ref _elegido, value); }
    public string Tono => EstadosMensaje.Tono(_estado);
    public string Ayuda => $"{Nombre}: {EstadosMensaje.Texto(_estado).ToLower(Formatos.Cultura)}";

    internal void Poner(EstadoPegadoMensaje estado)
    {
        _estado = estado;
        Avisar(nameof(Tono), nameof(Ayuda));
    }
}

/// <summary>Un dato fijo del piso elegido; al cambiarlo se guarda solo.</summary>
public sealed class DatoPisoVM(MensajesHuespedesVM padre, DatoPisoMensaje dato, string valor) : ModeloVista
{
    private string _valor = valor;

    public string Clave => dato.Clave;
    public string Nombre => dato.Nombre;
    public string Ayuda => dato.Ayuda + ". En los mensajes se escribe {" + dato.Nombre + "}; al cambiarlo, los mensajes que lo usan quedan «cambiados» hasta volver a pegarlos";
    public bool Editable => padre.PuedeEditar;

    public string Valor
    {
        get => _valor;
        set
        {
            if (!Fijar(ref _valor, value ?? "")) return;
            padre.DatoCambiado(this);
        }
    }
}

/// <summary>Una celda de «Qué está pegado en Avaibook».</summary>
public sealed record CeldaPegadoVM(string Tono, string Ayuda);

/// <summary>Una fila de «Qué está pegado en Avaibook»: un mensaje y su estado en cada piso e idioma.</summary>
public sealed record FilaPegadoVM(string Titulo, IReadOnlyList<CeldaPegadoVM> Celdas);

/// <summary>
/// Pestaña «Mensajes a huéspedes» de la ficha de Avaibook en Parámetros y tablas (facturacion/reservas/mensajes-a-huespedes, maqueta v2; hasta el
/// 2026-12-31 estuvo en Ventas por facturar): la secuencia de mensajes que recibe el huésped, con
/// quién envía cada uno. Los de Avaibook se escriben aquí, por idioma, y se pegan a mano en sus plantillas automáticas («Copiar el asunto», «Copiar el
/// cuerpo» y «Marcar como pegado en Avaibook»), una por piso e idioma; los datos fijos de cada piso se insertan solos. El punto de cada idioma dice si lo
/// pegado sigue al día. Los que envía ProContaVF (1b, 3b y 4) enseñan su texto y se cambian aquí mismo (propietario 2026-12-30): el del 3b y el del 4 es
/// el mismo de su conexión en Integraciones. El paso 0 son los datos fijos de cada piso, y «Qué está pegado» va en una franja aparte.
/// </summary>
public sealed class MensajesHuespedesVM : ModeloVista
{
    /// <summary>Página de Avaibook donde se crean las plantillas de los mensajes automáticos.</summary>
    public const string WebPlantillas = "https://app.avaibook.com/";

    private readonly ContextoMensajesHuespedes _c;
    private EstadoMensajesHuespedes _estado = new([], new Dictionary<int, IReadOnlyDictionary<string, string>>(), []);
    private bool _cargado;
    private FilaMensajeVM _seleccionado;
    private PisoMensajeVM? _piso;
    private IdiomaMensajeVM _idioma;
    private string _asunto = "";
    private string _cuerpo = "";
    private string _asuntoGuardado = "";
    private string _cuerpoGuardado = "";
    private bool _propio;
    private string _textoProConta = "";
    private string _textoProContaGuardado = "";
    private string? _error;

    public MensajesHuespedesVM(ContextoMensajesHuespedes contexto)
    {
        _c = contexto;
        foreach (var m in CatalogoMensajesHuespedes.Mensajes) Mensajes.Add(new FilaMensajeVM(m));
        foreach (var (codigo, nombre) in CatalogoMensajesHuespedes.Idiomas) Idiomas.Add(new IdiomaMensajeVM(codigo, nombre));
        _seleccionado = Mensajes[0];
        _idioma = Idiomas[0];
        _idioma.Elegido = true;
        GuardarCommand = new ComandoDelegado(() => _ = GuardarAsync(), () => PuedeEditar && Cambiado);
        CopiarAsuntoCommand = new ComandoDelegado(CopiarAsunto, () => HayTexto);
        CopiarCuerpoCommand = new ComandoDelegado(() => _ = CopiarCuerpoAsync(), () => HayTexto && MotivoNoPegar is null);
        MarcarPegadoCommand = new ComandoDelegado(() => _ = MarcarPegadoAsync(), () => PuedeEditar && HayTexto && MotivoNoPegar is null);
        DesmarcarPegadoCommand = new ComandoDelegado(() => _ = DesmarcarPegadoAsync(), () => PuedeEditar && Pegado is not null);
        EmpezarDesdeEspanolCommand = new ComandoDelegado(EmpezarDesdeEspanol, () => PuedeEditar && SinTraducir);
        ElegirIdiomaCommand = new ComandoDelegado(p => { if (p is IdiomaMensajeVM i) Idioma = i; });
        AbrirPlantillasCommand = new ComandoDelegado(() => _c.AbrirWeb(WebPlantillas));
        ComoSePegaCommand = new ComandoDelegado(ComoSePega);
        TextoPropioCommand = new ComandoDelegado(() => _ = TextoPropioAsync(), () => PuedeEditar && DeAvaibook && _piso is not null && !_propio && HayTexto);
        TextoComunCommand = new ComandoDelegado(() => _ = TextoComunAsync(), () => PuedeEditar && DeAvaibook && _piso is not null && _propio);
        TextoDeFabricaCommand = new ComandoDelegado(() => TextoProConta = DefectoProConta, () => PuedeEditar && DeProConta && Normal(_textoProConta) != DefectoProConta);
    }

    public ICommand TextoDeFabricaCommand { get; }
    public ICommand TextoPropioCommand { get; }
    public ICommand TextoComunCommand { get; }

    // ---------- texto propio del piso (propietario 2026-12-31) ----------

    /// <summary>Si lo que se ve y se guarda es el texto propio del piso elegido, y no el común a todos.</summary>
    public bool Propio => _propio;
    public bool Comun => !_propio;
    public string OrigenTexto => _propio ? $"Texto propio de {_piso?.Nombre}" : "Texto común a todos los pisos";
    public string TonoOrigen => _propio ? "av" : "gr";
    public string AyudaOrigen => _propio
        ? "Este piso tiene su propia versión de este mensaje en este idioma: lo que cambies aquí no toca a los demás pisos"
        : "Este texto lo comparten todos los pisos que no tienen uno propio: lo que cambies aquí vale para todos ellos";
    public string AyudaTextoPropio => _propio ? "Este piso ya tiene su texto propio"
        : "Da a este piso su propia versión de este mensaje en este idioma, partiendo del texto común, para adaptarla sin tocar a los demás pisos";
    public string AyudaTextoComun => _propio ? "Descarta el texto propio de este piso: volverá a usar el texto común" : "Este piso ya usa el texto común";

    private async Task TextoPropioAsync()
    {
        if (Servicio is not { } servicio || _piso is not { } piso || _propio) return;
        // Lo que hubiera sin guardar pasa a ser del piso: el común queda como estaba.
        var (codigo, idioma, asunto, cuerpo) = (_seleccionado.Numero, _idioma.Codigo, _asunto.Trim(), Normal(_cuerpo));
        try
        {
            await servicio.GuardarTextoPisoAsync(_c.IdSociedad, piso.IdActivo, codigo, idioma, asunto, cuerpo, _c.Operador);
            _estado = await servicio.LeerAsync(_c.IdSociedad);
            Error = null;
            _c.Avisar($"{piso.Nombre} tiene ahora su propio texto de «{TituloMensaje}» en {_idioma.Nombre.ToLower(Formatos.Cultura)}. El texto común no ha cambiado.");
        }
        catch (Exception ex)
        {
            Error = "No he podido crear el texto propio: " + TextoError(ex);
            return;
        }
        CargarTexto();
    }

    private async Task TextoComunAsync()
    {
        if (Servicio is not { } servicio || _piso is not { } piso || !_propio) return;
        if (!_c.Confirmar($"Volver al texto común en {piso.Nombre}",
                $"Se borra el texto propio de {piso.Nombre} para «{TituloMensaje}» en {_idioma.Nombre.ToLower(Formatos.Cultura)} y el piso vuelve a usar el texto común. No se puede deshacer.",
                "Borrar el texto propio")) return;
        try
        {
            await servicio.GuardarTextoPisoAsync(_c.IdSociedad, piso.IdActivo, _seleccionado.Numero, _idioma.Codigo, "", "", _c.Operador);
            _estado = await servicio.LeerAsync(_c.IdSociedad);
            Error = null;
            _c.Avisar($"{piso.Nombre} vuelve a usar el texto común de «{TituloMensaje}».");
        }
        catch (Exception ex)
        {
            Error = "No he podido borrar el texto propio: " + TextoError(ex);
            return;
        }
        CargarTexto();
    }

    private ServicioMensajesHuespedes? Servicio => _c.Servicio();
    public bool PuedeEditar => Servicio is not null && _c.PuedeEditar();

    public ObservableCollection<FilaMensajeVM> Mensajes { get; } = [];
    public ObservableCollection<PisoMensajeVM> Pisos { get; } = [];
    public ObservableCollection<IdiomaMensajeVM> Idiomas { get; } = [];
    public ObservableCollection<DatoPisoVM> DatosPiso { get; } = [];
    public ObservableCollection<string> CabecerasPegado { get; } = [];
    public ObservableCollection<FilaPegadoVM> FilasPegado { get; } = [];

    public ICommand GuardarCommand { get; }
    public ICommand CopiarAsuntoCommand { get; }
    public ICommand CopiarCuerpoCommand { get; }
    public ICommand MarcarPegadoCommand { get; }
    public ICommand DesmarcarPegadoCommand { get; }
    public ICommand EmpezarDesdeEspanolCommand { get; }
    public ICommand ElegirIdiomaCommand { get; }
    public ICommand AbrirPlantillasCommand { get; }
    public ICommand ComoSePegaCommand { get; }

    public IReadOnlyList<(string Parametro, string Nombre)> Parametros => CatalogoMensajesHuespedes.Parametros;
    public IReadOnlyList<DatoPisoMensaje> DatosDisponibles => CatalogoMensajesHuespedes.DatosPiso;

    // ---------- selección ----------

    public FilaMensajeVM Seleccionado
    {
        get => _seleccionado;
        set
        {
            if (value is null || ReferenceEquals(value, _seleccionado)) return;
            GuardarPendiente();
            _seleccionado = value;
            Avisar();
            CargarTexto();
        }
    }

    public PisoMensajeVM? Piso
    {
        get => _piso;
        set
        {
            if (value is null || value == _piso) return;
            GuardarPendiente();
            _piso = value;
            Avisar();
            CargarDatosPiso();
            CargarTexto();
        }
    }

    public IdiomaMensajeVM Idioma
    {
        get => _idioma;
        set
        {
            if (value is null || ReferenceEquals(value, _idioma)) return;
            GuardarPendiente();
            _idioma.Elegido = false;
            _idioma = value;
            _idioma.Elegido = true;
            Avisar();
            CargarTexto();
        }
    }

    public bool DeAvaibook => _seleccionado.DeAvaibook;
    public bool EsDatos => _seleccionado.EsDatos;
    public bool DeProConta => !_seleccionado.DeAvaibook && !_seleccionado.EsDatos;
    /// <summary>Si lo elegido depende del piso (los mensajes de Avaibook y el paso 0).</summary>
    public bool ConPiso => DeAvaibook || EsDatos;
    public string TituloMensaje => $"{_seleccionado.Numero} · {_seleccionado.Titulo}";
    public string Evento => _seleccionado.Datos.Evento;
    public string Cuando => _seleccionado.Datos.Cuando;
    public string Adjunto => _seleccionado.Datos.Adjunto;
    public string Explicacion => _seleccionado.Datos.Explicacion;
    public string Alojamiento => _piso is null ? "—" : $"Solo {_piso.Nombre} (una plantilla por piso)";
    public bool EsEspanol => _idioma.Codigo == CatalogoMensajesHuespedes.Espanol;
    public bool ConBase => DeAvaibook && !EsEspanol;
    public string TituloIdioma => _idioma.Nombre + (EsEspanol ? " (texto base)" : "");
    public bool HayPisos => Pisos.Count > 0;
    public string? SinPisos => !_cargado || HayPisos ? null
        : "No hay ningún piso: relaciona cada alojamiento de Avaibook con su activo en Parámetros y tablas › Integraciones › «Avaibook · Alojamientos». Hasta entonces los textos se pueden escribir, pero no marcar como pegados.";
    public string? Error { get => _error; private set => Fijar(ref _error, value); }

    // ---------- texto ----------

    public string Asunto
    {
        get => _asunto;
        set { if (Fijar(ref _asunto, value ?? "")) TextoTocado(); }
    }

    public string Cuerpo
    {
        get => _cuerpo;
        set { if (Fijar(ref _cuerpo, value ?? "")) TextoTocado(); }
    }

    private bool Cambiado => DeProConta ? Normal(_textoProConta) != _textoProContaGuardado
        : DeAvaibook && (_asunto.Trim() != _asuntoGuardado || Normal(_cuerpo) != _cuerpoGuardado);

    // ---------- texto de los mensajes que envía ProContaVF ----------

    private string DefectoProConta => CatalogoMensajesHuespedes.DefectoProConta(_seleccionado.Numero) ?? "";

    public string TextoProConta
    {
        get => _textoProConta;
        set
        {
            if (!Fijar(ref _textoProConta, value ?? "")) return;
            Avisar(nameof(VistaPreviaProConta), nameof(AvisoProConta), nameof(EstadoProConta), nameof(AyudaGuardar));
            CommandManager.InvalidateRequerySuggested();
        }
    }

    /// <summary>Si el texto se puede cambiar: con permiso y con la conexión del mensaje dada de alta.</summary>
    public bool ProContaEditable => PuedeEditar && DeProConta && _estado.ConConexion(_seleccionado.Numero);

    public string MarcasProConta => !DeProConta ? "" : "Marcas que rellena el programa: "
        + string.Join(", ", CatalogoMensajesHuespedes.MarcasProConta(_seleccionado.Numero).Select(m => "{" + m + "}"))
        + $". Si falta {{{CatalogoMensajesHuespedes.MarcasProConta(_seleccionado.Numero)[0]}}}, va al final.";

    /// <summary>Lo que impide guardar o conviene saber: conexión sin dar de alta o texto demasiado largo.</summary>
    public string? AvisoProConta
    {
        get
        {
            if (!DeProConta || !_cargado) return null;
            var codigo = _seleccionado.Numero;
            if (!_estado.ConConexion(codigo))
                return $"Este mensaje aún no sale: falta dar de alta la conexión en {CatalogoMensajesHuespedes.DondeProConta(codigo)}. Hasta entonces se ve el texto de fábrica y no se puede cambiar.";
            var maximo = CatalogoMensajesHuespedes.LongitudProConta(codigo);
            return Normal(_textoProConta).Length > maximo
                ? $"El texto es demasiado largo ({Normal(_textoProConta).Length} caracteres): no cabría en el chat de Avaibook. Acórtalo a {maximo} como mucho."
                : null;
        }
    }

    public string EstadoProConta => !DeProConta ? "" : Cambiado ? "texto sin guardar" : _estado.TextoProConta(_seleccionado.Numero) is null ? "texto de fábrica" : "texto propio";

    /// <summary>El mensaje como lo recibirá el huésped, con datos de ejemplo en las marcas.</summary>
    public string VistaPreviaProConta
    {
        get
        {
            if (!DeProConta) return "";
            var texto = Normal(_textoProConta).Length == 0 ? DefectoProConta : Normal(_textoProConta);
            var marcas = CatalogoMensajesHuespedes.MarcasProConta(_seleccionado.Numero);
            if (!texto.Contains("{" + marcas[0] + "}", StringComparison.Ordinal)) texto += "\n{" + marcas[0] + "}";
            var entrada = DateTime.Today.AddDays(7);
            return texto.Replace("{enlace}", "https://(enlace de la reserva)", StringComparison.Ordinal)
                .Replace("{codigo}", "123456", StringComparison.Ordinal)
                .Replace("{huesped}", "Ana García", StringComparison.Ordinal)
                .Replace("{piso}", Pisos.FirstOrDefault()?.Nombre ?? "el piso", StringComparison.Ordinal)
                .Replace("{entrada}", Formatos.Fecha(entrada), StringComparison.Ordinal)
                .Replace("{salida}", Formatos.Fecha(entrada.AddDays(3)), StringComparison.Ordinal)
                .Replace("{horaDesde}", "15:00", StringComparison.Ordinal)
                .Replace("{horaHasta}", "11:00", StringComparison.Ordinal);
        }
    }
    private bool HayTexto => DeAvaibook && Normal(_cuerpo).Length > 0;
    public bool SinTraducir => DeAvaibook && Normal(_cuerpo).Length == 0;
    public bool ConTexto => DeAvaibook && !SinTraducir;

    private static string Normal(string? t) => (t ?? "").Replace("\r\n", "\n").Trim();

    private IReadOnlyDictionary<string, string> DatosDelPiso => _piso is null ? new Dictionary<string, string>() : _estado.Datos(_piso.IdActivo);

    public VistaPreviaMensaje VistaPrevia => new(_cuerpo, DatosDelPiso);
    public VistaPreviaMensaje VistaPreviaBase => new(_estado.Texto(_seleccionado.Numero, CatalogoMensajesHuespedes.Espanol, _piso?.IdActivo)?.Cuerpo ?? "", DatosDelPiso);
    public string AsuntoBase => _estado.Texto(_seleccionado.Numero, CatalogoMensajesHuespedes.Espanol, _piso?.IdActivo)?.Asunto ?? "";

    /// <summary>Lo que falta para poder pegar el mensaje: datos del piso sin rellenar o marcas «{…}» que no son ningún dato.</summary>
    public string? MotivoNoPegar
    {
        get
        {
            if (!HayTexto) return null;
            if (FormatoMensajeHuesped.DatosDesconocidos(_cuerpo) is { Count: > 0 } raros)
                return $"El texto lleva {string.Join(", ", raros.Select(r => "{" + r + "}"))}, que no es ningún dato del piso. Corrígelo con el botón «Dato del piso».";
            if (_piso is null) return "Elige un piso.";
            var datos = DatosDelPiso;
            var faltan = FormatoMensajeHuesped.DatosUsados(_cuerpo).Where(d => !datos.TryGetValue(d.Clave, out var v) || string.IsNullOrWhiteSpace(v)).Select(d => "«" + d.Nombre + "»").ToList();
            return faltan.Count == 0 ? null : $"Faltan datos de {_piso.Nombre}: {string.Join(", ", faltan)}. Rellénalos en el paso 0, «Datos de cada piso».";
        }
    }

    private EstadoPegadoMensaje EstadoActual => _piso is null || !DeAvaibook ? EstadoPegadoMensaje.SinPegar
        : SinTraducir ? EstadoPegadoMensaje.SinTraducir
        : Pegado is not { } p ? EstadoPegadoMensaje.SinPegar
        : p.Huella == FormatoMensajeHuesped.Huella(_asunto, _cuerpo, DatosDelPiso) ? EstadoPegadoMensaje.AlDia : EstadoPegadoMensaje.Cambiado;

    private PegadoMensajeHuesped? Pegado => _piso is null ? null : _estado.Pegado(_seleccionado.Numero, _piso.IdActivo, _idioma.Codigo);

    public string TextoEstado => EstadosMensaje.Texto(EstadoActual);
    public string TonoEstado => EstadosMensaje.Tono(EstadoActual);

    public string TextoFechas
    {
        get
        {
            if (!DeAvaibook) return "";
            var cambio = _estado.Texto(_seleccionado.Numero, _idioma.Codigo, _piso?.IdActivo)?.FechaCambio;
            var partes = new List<string>();
            if (Pegado is { } p) partes.Add($"Pegado el {Formatos.Fecha(p.FechaPegado)}");
            if (Cambiado) partes.Add("texto sin guardar");
            else if (cambio is DateTime c) partes.Add($"texto cambiado el {Formatos.Fecha(c)}");
            else if (ConTexto) partes.Add("texto de fábrica");
            return string.Join(" · ", partes);
        }
    }

    public string AyudaGuardar => !PuedeEditar ? "Tu grupo no puede cambiar Parámetros y tablas"
        : DeAvaibook && Cambiado ? (_propio ? $"Guarda el asunto y el cuerpo solo para {_piso?.Nombre}, en este idioma" : "Guarda el asunto y el cuerpo en este idioma para todos los pisos que usan el texto común")
        : DeProConta ? (AvisoProConta ?? (Cambiado ? "Guarda el texto: es el que enviará el programa a partir de ahora" : "No hay cambios que guardar; el texto también se guarda solo al cambiar de mensaje o de pestaña"))
        : Cambiado ? "Guarda el asunto y el cuerpo de este mensaje en este idioma" : "No hay cambios que guardar; el texto también se guarda solo al cambiar de mensaje, de idioma o de pestaña";
    public string AyudaCopiarAsunto => HayTexto ? "Copia el asunto para pegarlo en «Asunto del email» de la plantilla de Avaibook" : "Aún no hay texto en este idioma";
    public string AyudaCopiarCuerpo => !HayTexto ? "Aún no hay texto en este idioma"
        : MotivoNoPegar ?? "Copia el cuerpo con su formato y los datos del piso para pegarlo en «Descripción» de la plantilla de Avaibook, con el editor en modo código";
    public string AyudaMarcar => !PuedeEditar ? "Tu grupo no puede cambiar Parámetros y tablas" : !HayTexto ? "Aún no hay texto en este idioma"
        : MotivoNoPegar ?? "Apunta que este mensaje, piso e idioma ya está pegado en Avaibook con el texto de ahora";
    public string AyudaDesmarcar => Pegado is null ? "Este mensaje, piso e idioma no está marcado como pegado" : "Quita la marca de pegado, si se marcó por error o se ha borrado la plantilla en Avaibook";

    private void TextoTocado()
    {
        Avisar(nameof(VistaPrevia), nameof(SinTraducir), nameof(ConTexto), nameof(MotivoNoPegar), nameof(TextoEstado), nameof(TonoEstado), nameof(TextoFechas),
            nameof(AyudaGuardar), nameof(AyudaCopiarAsunto), nameof(AyudaCopiarCuerpo), nameof(AyudaMarcar));
        _idioma.Poner(EstadoActual);
        CommandManager.InvalidateRequerySuggested();
    }

    // ---------- carga ----------

    /// <summary>Al abrir la pestaña: lee lo guardado.</summary>
    public Task AlMostrar() => LeerAsync();

    /// <summary>Al dejar la pestaña o cerrar la pantalla: guarda el texto que se estuviera escribiendo.</summary>
    public void AlOcultar() => GuardarPendiente();

    private async Task LeerAsync()
    {
        if (Servicio is not { } servicio) { Error = "Los mensajes a huéspedes no están disponibles en esta sesión."; return; }
        try
        {
            _estado = await servicio.LeerAsync(_c.IdSociedad);
            Error = null;
        }
        catch (Exception ex)
        {
            Error = "No he podido leer los mensajes guardados: " + TextoError(ex);
            return;
        }
        var pisos = _c.Pisos().OrderBy(p => p.Nombre, StringComparer.CurrentCultureIgnoreCase).ToList();
        if (!Pisos.SequenceEqual(pisos))
        {
            var elegido = _piso?.IdActivo;
            Pisos.Clear();
            foreach (var p in pisos) Pisos.Add(p);
            _piso = Pisos.FirstOrDefault(p => p.IdActivo == elegido) ?? Pisos.FirstOrDefault();
            Avisar(nameof(Piso), nameof(HayPisos));
        }
        var primera = !_cargado;
        _cargado = true;
        Avisar(nameof(SinPisos));
        if (primera || !Cambiado) CargarTexto();
        CargarDatosPiso();
        Refrescar();
    }

    private void CargarTexto()
    {
        var t = DeAvaibook ? _estado.Texto(_seleccionado.Numero, _idioma.Codigo, _piso?.IdActivo) : null;
        // Propio si el piso tiene su versión en este idioma; un idioma aún sin traducir nace propio si el español del piso lo es, para no pisar el común.
        _propio = DeAvaibook && _piso is { } p && (_estado.TextoPropio(_seleccionado.Numero, p.IdActivo, _idioma.Codigo) is not null
            || (t is null && _estado.TextoPropio(_seleccionado.Numero, p.IdActivo, CatalogoMensajesHuespedes.Espanol) is not null));
        Avisar(nameof(Propio), nameof(Comun), nameof(OrigenTexto), nameof(TonoOrigen), nameof(AyudaOrigen), nameof(AyudaTextoPropio), nameof(AyudaTextoComun));
        _asunto = _asuntoGuardado = (t?.Asunto ?? "").Trim();
        _cuerpo = _cuerpoGuardado = Normal(t?.Cuerpo);
        _textoProConta = _textoProContaGuardado = DeProConta ? _estado.TextoProConta(_seleccionado.Numero) ?? DefectoProConta : "";
        Avisar(nameof(TextoProConta), nameof(EsDatos), nameof(ConPiso), nameof(MarcasProConta));
        Avisar(nameof(Asunto), nameof(Cuerpo), nameof(DeAvaibook), nameof(DeProConta), nameof(TituloMensaje), nameof(Evento), nameof(Cuando), nameof(Adjunto),
            nameof(Explicacion), nameof(EsEspanol), nameof(ConBase), nameof(TituloIdioma), nameof(VistaPreviaBase), nameof(AsuntoBase));
        Refrescar();
    }

    private void CargarDatosPiso()
    {
        DatosPiso.Clear();
        if (_piso is null) return;
        var datos = _estado.Datos(_piso.IdActivo);
        foreach (var d in CatalogoMensajesHuespedes.DatosPiso) DatosPiso.Add(new DatoPisoVM(this, d, datos.GetValueOrDefault(d.Clave, "")));
    }

    /// <summary>Pone al día los puntos de los idiomas, la cuenta de cada mensaje y la tabla de lo pegado.</summary>
    private void Refrescar()
    {
        foreach (var i in Idiomas)
            i.Poner(ReferenceEquals(i, _idioma) ? EstadoActual : _piso is null || !DeAvaibook ? EstadoPegadoMensaje.SinPegar : _estado.Estado(_seleccionado.Numero, _piso.IdActivo, i.Codigo));
        var claves = CatalogoMensajesHuespedes.DatosPiso.Select(d => d.Clave).ToList();
        Mensajes.First(m => m.EsDatos).ContarDatos(
            Pisos.Sum(p => claves.Count(k => _estado.Datos(p.IdActivo).TryGetValue(k, out var v) && !string.IsNullOrWhiteSpace(v))), Pisos.Count * claves.Count);
        foreach (var m in Mensajes.Where(m => !m.EsDatos))
            m.Contar(Pisos.SelectMany(p => Idiomas.Select(i => _estado.Estado(m.Numero, p.IdActivo, i.Codigo))).ToList());

        CabecerasPegado.Clear();
        FilasPegado.Clear();
        foreach (var p in Pisos)
            foreach (var i in Idiomas)
                CabecerasPegado.Add($"{p.Nombre}\n{i.Codigo.ToUpperInvariant()}");
        int ok = 0, total = 0;
        foreach (var m in Mensajes.Where(m => m.DeAvaibook))
        {
            var celdas = new List<CeldaPegadoVM>();
            foreach (var p in Pisos)
                foreach (var i in Idiomas)
                {
                    var e = _estado.Estado(m.Numero, p.IdActivo, i.Codigo);
                    total++;
                    if (e == EstadoPegadoMensaje.AlDia) ok++;
                    celdas.Add(new(EstadosMensaje.Tono(e), $"{m.Titulo} · {p.Nombre} · {i.Nombre}: {EstadosMensaje.Texto(e).ToLower(Formatos.Cultura)}"));
                }
            FilasPegado.Add(new($"{m.Numero} · {m.Titulo}", celdas));
        }
        ResumenPegado = $"{ok} de {total} al día";
        Avisar(nameof(ResumenPegado), nameof(Alojamiento), nameof(VistaPrevia), nameof(VistaPreviaBase), nameof(SinTraducir), nameof(ConTexto), nameof(MotivoNoPegar),
            nameof(TextoEstado), nameof(TonoEstado), nameof(TextoFechas), nameof(AyudaGuardar), nameof(AyudaCopiarAsunto), nameof(AyudaCopiarCuerpo), nameof(AyudaMarcar), nameof(AyudaDesmarcar),
            nameof(ProContaEditable), nameof(AvisoProConta), nameof(EstadoProConta), nameof(VistaPreviaProConta));
        CommandManager.InvalidateRequerySuggested();
    }

    public string ResumenPegado { get; private set; } = "";

    // ---------- guardar ----------

    /// <summary>Guarda en segundo plano el texto en curso (se llama antes de cambiar de mensaje, de idioma o de pestaña).</summary>
    private void GuardarPendiente()
    {
        if (PuedeEditar && Cambiado && (DeAvaibook || AvisoProConta is null)) _ = GuardarAsync();
    }

    private async Task<bool> GuardarProContaAsync(ServicioMensajesHuespedes servicio)
    {
        if (AvisoProConta is { } aviso) { _c.Avisar(aviso); return false; }
        var (codigo, texto) = (_seleccionado.Numero, Normal(_textoProConta));
        try
        {
            if (!await servicio.GuardarTextoProContaAsync(_c.IdSociedad, codigo, texto, _c.Operador))
            {
                Error = $"No he guardado el texto: no hay conexión dada de alta en {CatalogoMensajesHuespedes.DondeProConta(codigo)}.";
                return false;
            }
            _estado = await servicio.LeerAsync(_c.IdSociedad);
            Error = null;
            _c.Avisar($"Guardado el texto de «{codigo} · {Mensajes.First(m => m.Numero == codigo).Titulo}»: es el que enviará el programa a partir de ahora.");
        }
        catch (Exception ex)
        {
            Error = "No he podido guardar el texto: " + TextoError(ex);
            return false;
        }
        if (_seleccionado.Numero == codigo && Normal(_textoProConta) == texto)
        {
            // Vacío vuelve al de fábrica: se enseña, para que no quede la caja en blanco.
            _textoProContaGuardado = texto;
            if (texto.Length == 0) { _textoProConta = _textoProContaGuardado = DefectoProConta; Avisar(nameof(TextoProConta)); }
        }
        Refrescar();
        return true;
    }

    private async Task<bool> GuardarAsync()
    {
        if (Servicio is not { } servicio || !Cambiado) return true;
        if (DeProConta) return await GuardarProContaAsync(servicio);
        var (codigo, idioma, asunto, cuerpo) = (_seleccionado.Numero, _idioma.Codigo, _asunto.Trim(), Normal(_cuerpo));
        var (propio, piso) = (_propio, _piso);
        // El texto de fábrica sin tocar no se guarda: así un cambio futuro del de fábrica no queda tapado.
        try
        {
            if (propio && piso is not null) await servicio.GuardarTextoPisoAsync(_c.IdSociedad, piso.IdActivo, codigo, idioma, asunto, cuerpo, _c.Operador);
            else await servicio.GuardarTextoAsync(_c.IdSociedad, codigo, idioma, asunto, cuerpo, _c.Operador);
            _estado = await servicio.LeerAsync(_c.IdSociedad);
            Error = null;
        }
        catch (Exception ex)
        {
            Error = "No he podido guardar el texto: " + TextoError(ex);
            return false;
        }
        if (_seleccionado.Numero == codigo && _idioma.Codigo == idioma && _piso == piso && _propio == propio && _asunto.Trim() == asunto && Normal(_cuerpo) == cuerpo)
        {
            _asuntoGuardado = asunto;
            _cuerpoGuardado = cuerpo;
        }
        Refrescar();
        return true;
    }

    internal void DatoCambiado(DatoPisoVM dato) => _ = GuardarDatoAsync(dato);

    private async Task GuardarDatoAsync(DatoPisoVM dato)
    {
        if (Servicio is not { } servicio || _piso is not { } piso || !PuedeEditar) return;
        try
        {
            await servicio.GuardarDatoPisoAsync(_c.IdSociedad, piso.IdActivo, dato.Clave, dato.Valor);
            _estado = await servicio.LeerAsync(_c.IdSociedad);
            Error = null;
            _c.Avisar($"Guardado «{dato.Nombre}» de {piso.Nombre}. Los mensajes pegados que lo usan quedan como «cambiados» hasta volver a pegarlos.");
        }
        catch (Exception ex)
        {
            Error = $"No he podido guardar «{dato.Nombre}»: " + TextoError(ex);
        }
        Refrescar();
    }

    // ---------- copiar y marcar ----------

    private void CopiarAsunto() =>
        _c.Avisar(_c.Copiar(_asunto.Trim()) ? "Asunto copiado." : "No he podido copiar: otro programa está usando el portapapeles. Vuelve a intentarlo.");

    private async Task CopiarCuerpoAsync()
    {
        if (MotivoNoPegar is not null) return;
        if (PuedeEditar && !await GuardarAsync()) return;
        var html = FormatoMensajeHuesped.Html(_cuerpo, DatosDelPiso);
        _c.Avisar(_c.Copiar(html)
            ? $"Cuerpo copiado con su formato y los datos de {_piso?.Nombre}. Pégalo en Avaibook con el editor en modo código."
            : "No he podido copiar: otro programa está usando el portapapeles. Vuelve a intentarlo.");
    }

    private async Task MarcarPegadoAsync()
    {
        if (Servicio is not { } servicio || _piso is not { } piso || MotivoNoPegar is not null) return;
        if (!await GuardarAsync()) return;
        try
        {
            await servicio.MarcarPegadoAsync(_c.IdSociedad, _seleccionado.Numero, piso.IdActivo, _idioma.Codigo,
                FormatoMensajeHuesped.Huella(_asunto, _cuerpo, DatosDelPiso), _c.Operador);
            _estado = await servicio.LeerAsync(_c.IdSociedad);
            Error = null;
            _c.Avisar($"Apuntado como pegado en Avaibook: {TituloMensaje}, {piso.Nombre}, {_idioma.Nombre}.");
        }
        catch (Exception ex)
        {
            Error = "No he podido apuntarlo como pegado: " + TextoError(ex);
        }
        Refrescar();
    }

    private async Task DesmarcarPegadoAsync()
    {
        if (Servicio is not { } servicio || _piso is not { } piso) return;
        try
        {
            await servicio.DesmarcarPegadoAsync(piso.IdActivo, _seleccionado.Numero, _idioma.Codigo);
            _estado = await servicio.LeerAsync(_c.IdSociedad);
            Error = null;
        }
        catch (Exception ex)
        {
            Error = "No he podido quitar la marca: " + TextoError(ex);
        }
        Refrescar();
    }

    private void EmpezarDesdeEspanol()
    {
        if (_estado.Texto(_seleccionado.Numero, CatalogoMensajesHuespedes.Espanol, _piso?.IdActivo) is not { } t) return;
        Asunto = t.Asunto;
        Cuerpo = Normal(t.Cuerpo);
    }

    private void ComoSePega() => _c.Informar("Cómo se pega un mensaje en Avaibook",
        "Avaibook no deja crear sus plantillas desde fuera, así que cada mensaje se pega a mano, una plantilla por piso.",
        [
            "1. En Avaibook, abre Conversaciones › Mensajes automáticos y crea una plantilla nueva (no se pueden duplicar).",
            "2. Elige el evento y el momento que dice aquí «Evento» y «Cuándo»; marca «Enviar aunque la reserva llegue con menos antelación» donde se indica.",
            "3. Asocia la plantilla solo al piso elegido aquí.",
            "4. En la pestaña de cada idioma: «Copiar el asunto» y pégalo en «Asunto del email»; «Copiar el cuerpo», pon el editor de Avaibook en modo código y pégalo en «Descripción».",
            "5. Adjunta el PDF que indique «Adjunto», si lo hay, y guarda la plantilla.",
            "6. Haz un «Envío de prueba» a tu correo para ver cómo llega.",
            "7. De vuelta aquí, pulsa «Marcar como pegado en Avaibook». Si después cambias el texto o un dato del piso, el punto pasa a ámbar hasta que lo vuelvas a pegar.",
        ]);

    private static string TextoError(Exception ex) => ex is ProConta.Datos.Persistencia.ExcepcionDatos d ? d.Error.TextoOperador() : ex.Message;
}
