using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Input;
using ProConta.Contabilidad.Certificados;
using ProConta.Contabilidad.UI.ModelosTributarios;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;
using ProConta.Nucleo.Resultados;
using ProConta.UI.Base.Comandos;
using ProConta.UI.Base.Contenedor;
using ProConta.UI.Base.Controles;
using ProConta.UI.Base.Formato;
using ProConta.UI.Base.Modelos;

namespace ProConta.Contabilidad.UI.Certificados;

/// <summary>Contexto de la pantalla Certificados y lo que abre fuera de ella.</summary>
public sealed record ContextoCertificados(ServicioCertificados Servicio, ContextoSociedadEjercicio Trabajo, string RazonSocial, Actor Actor, Action<string> Avisar)
{
    /// <summary>Convierte el HTML del documento en PDF (A4).</summary>
    public Func<string, byte[]>? HtmlAPdf { get; init; }
    /// <summary>Abre un fichero con el programa del equipo.</summary>
    public Action<string>? AbrirFichero { get; init; }
    /// <summary>Abre un documento en Documentos.</summary>
    public Action<int>? AbrirDocumento { get; init; }
    /// <summary>Abre la ficha de un tercero; el texto dice la pestaña: «Contacto», «Ventas» o null.</summary>
    public Action<int, string?>? AbrirFicha { get; init; }
    /// <summary>Abre Contabilidad › Modelos tributarios en el año («0A») de un modelo.</summary>
    public Action<string>? AbrirModelo { get; init; }
    /// <summary>
    /// Envía un lote de correo (uno por tercero) con el seguimiento de lotes del programa: la descripción del lote y, de cada correo, su referencia y
    /// cómo prepararlo.
    /// </summary>
    public Func<string, IReadOnlyList<(string Referencia, Func<Task<Resultado<CorreoCertificados>>> Preparar)>, Task>? EnviarLote { get; init; }
    /// <summary>WhatsApp (integraciones/whatsapp E4): «Enviar por WhatsApp…» del documento de un tercero. Null, sin WhatsApp activo.</summary>
    public ProConta.UI.Base.Envios.IEnvioWhatsApp? WhatsApp { get; set; }
}

/// <summary>Una fila del diálogo de envío: el tercero, su documento, a quién va y cómo sale.</summary>
public sealed record FilaEnvioCertificado(string Tercero, string Documento, string Para, string Como, int? IdTercero, bool SinEmail);

/// <summary>Lo que enseña el diálogo «Enviar por correo».</summary>
public sealed record DatosEnvioCertificados(IReadOnlyList<FilaEnvioCertificado> Filas, int Correos, int Borradores, int SinEmail, int SinGenerar, string Asunto, string Texto);

/// <summary>Diálogos de la pantalla (en pruebas se sustituyen por respuestas fijas).</summary>
public interface IDialogosCertificados
{
    int Preguntar(string titulo, string mensaje, IReadOnlyList<string>? detalles, params OpcionMensaje[] opciones);
    void MostrarErrores(string titulo, IReadOnlyList<Error> errores);
    /// <summary>El diálogo «Enviar por correo»: devuelve el asunto y el texto (quizá cambiados), o null si se cancela.</summary>
    (string Asunto, string Texto)? ConfirmarEnvio(DatosEnvioCertificados datos, Action<int> abrirFicha);
}

/// <summary>Un tipo en la lista de la izquierda (o «Todos»), con sus contadores.</summary>
public sealed class TipoCertificadoVM(TipoCertificado? tipo, string numero, string nombre, string descripcion) : ModeloVista
{
    private string _estadoModelo = "";
    private int _sinGenerar, _borradores, _definitivos, _enviados, _total;

    public TipoCertificado? Tipo { get; } = tipo;
    public string Numero { get; } = numero;
    public string Nombre { get; } = nombre;
    public string Descripcion { get; } = descripcion;
    public string EstadoModelo { get => _estadoModelo; set => Fijar(ref _estadoModelo, value); }
    public int SinGenerar { get => _sinGenerar; private set => Fijar(ref _sinGenerar, value); }
    public int Borradores { get => _borradores; private set => Fijar(ref _borradores, value); }
    public int Definitivos { get => _definitivos; private set => Fijar(ref _definitivos, value); }
    public string TextoEnviados => $"· {_enviados} de {_total} enviados";
    public string AyudaContadores => $"{_sinGenerar} sin generar, {_borradores} en borrador (o desactualizados) y {_definitivos} definitivos; {_enviados} de {_total} enviados por correo";

    public void Contar(IReadOnlyCollection<FilaCertificado> filas)
    {
        SinGenerar = filas.Count(f => f.Estado == EstadoCertificado.SinGenerar);
        Borradores = filas.Count(f => f.Estado is EstadoCertificado.Borrador or EstadoCertificado.Desactualizado);
        Definitivos = filas.Count(f => f.Estado == EstadoCertificado.Definitivo);
        _enviados = filas.Count(f => f.FechaEnvio is not null);
        _total = filas.Count;
        Avisar(nameof(TextoEnviados), nameof(AyudaContadores));
    }
}

/// <summary>Una fila de la tabla de terceros.</summary>
public sealed class FilaCertificadoVM(FilaCertificado fila, DestinoCertificados? destino, bool saleDefinitivo, Action alMarcar) : ModeloVista, ProConta.UI.Base.Tablas.IFilaMarcable
{
    private bool _marcado;

    public FilaCertificado Fila { get; } = fila;
    public DestinoCertificados? Destino { get; } = destino;
    public Certificado Calculado => Fila.Calculado;
    public string TipoCorto => $"{(byte)Fila.Tipo} · " + Fila.Tipo switch
    {
        TipoCertificado.Trabajo => "Trabajo", TipoCertificado.Profesionales => "Profesionales", TipoCertificado.Dividendos => "Dividendos",
        TipoCertificado.Alquileres => "Alquileres", TipoCertificado.Inquilinos => "Inquilinos", TipoCertificado.Empadronamiento => "Empadronamiento", _ => "347",
    };
    public string AyudaTipo => Calculado.Definicion.Nombre;
    public string Tercero => Calculado.Nombre;
    public string Detalle => Calculado.Detalle;
    public string Nif => Calculado.Nif;
    public string Importe => Formatos.Importe(Calculado.Importe);
    public string Retencion => Calculado.Retencion is decimal r ? Formatos.Importe(r) : "—";
    /// <summary>
    /// Sin NIF, sin la letra de control o incorrecto, o sin código postal en el 347 (certificados, propietario 2026-12-16 18:20): se ven en la fila y
    /// se generan y se envían como los demás; en el 347, con la nota de que no irá en el modelo hasta corregir el NIF.
    /// </summary>
    public bool NifConProblema => Calculado.ProblemaNif != ProblemaNif.Ninguno;
    public bool ConErrores => Calculado.ConErrores;
    public string AyudaNif => NifConProblema ? Calculado.Avisos[0].Ayuda : Nif;
    /// <summary>El primer aviso y, si hay más, «+N»; la ayuda los lleva todos.</summary>
    public string Aviso => Calculado.Avisos is { Count: > 0 } a ? a[0].Corto + (a.Count > 1 ? $" +{a.Count - 1}" : "") : "";
    public string AyudaAviso => string.Join(Environment.NewLine, Calculado.Avisos.Select(a => "• " + a.Ayuda));
    /// <summary>NIF: rojo, el NIF impide el modelo; CP: ámbar, solo falta el código postal.</summary>
    public string ClaseAviso => NifConProblema ? "NIF" : Calculado.SinCodigoPostal ? "CP" : "";
    public string Estado => Fila.Estado switch
    {
        EstadoCertificado.SinGenerar => "Sin generar",
        EstadoCertificado.Borrador => "Borrador",
        EstadoCertificado.Definitivo => "Definitivo",
        _ => Fila.YaNoSale ? "Ya no sale" : "Desactualizado",
    };
    public string ClaseEstado => Fila.Estado.ToString().ToUpperInvariant();
    public string AyudaEstado => Fila.Estado switch
    {
        EstadoCertificado.SinGenerar => $"Aún no se ha generado; si se genera ahora, sale {(saleDefinitivo ? "definitivo" : "como BORRADOR")}",
        EstadoCertificado.Borrador => saleDefinitivo ? "Generado como borrador; su modelo ya está presentado: «Volver a generar» lo hace definitivo" : "Generado como borrador: su modelo aún no está presentado",
        EstadoCertificado.Definitivo => "Generado como definitivo, con los importes del modelo presentado",
        _ => Fila.YaNoSale ? "Se generó, pero hoy el tercero ya no sale en el modelo: revisa si el documento sigue valiendo"
            : "Los importes de hoy no son los del documento guardado (una factura o un asiento ha cambiado): «Volver a generar» lo actualiza",
    };
    public string Generado => Fila.FechaGeneracion is DateTime f && Fila.Generado ? Formatos.Fecha(f) : "—";
    /// <summary>Firma electrónica del PDF vigente (firma-digital-pdf): la fecha, o por qué no.</summary>
    public string Firmado => Fila.FechaFirma is DateTime f && Fila.Generado ? Formatos.Fecha(f) : !FirmaCertificados.SeFirma(Fila.Tipo) ? "No se firma" : "—";
    public string AyudaFirmado => Fila.FechaFirma is not null && Fila.Generado ? $"Firmado electrónicamente por {Fila.Firmante} el {Fila.FechaFirma:dd/MM/yyyy HH:mm}"
        : !FirmaCertificados.SeFirma(Fila.Tipo) ? "Este documento no certifica nada en nombre de la sociedad: no se firma"
        : !Fila.Generado ? "Aún no se ha generado"
        : !Fila.Definitivo ? "Los borradores no se firman"
        : "Sin firma electrónica: «Firmar» (clic derecho) lo firma con el certificado de la empresa";
    public bool SinEmail => Destino is { TieneEmail: false } || Calculado.IdTercero is null;
    public string Enviado => Fila.FechaEnvio is DateTime f ? Formatos.Fecha(f) : SinEmail ? "Sin email" : "—";
    public string AyudaEnviado => Fila.FechaEnvio is not null ? $"Enviado a {Fila.EnviadoA}"
        : Calculado.IdTercero is null ? "Este NIF no tiene ficha de tercero: no se le puede enviar"
        : Destino is { TieneEmail: false } d ? $"{d.Motivo}: no se le puede enviar. Añade o marca su email en la pestaña Contacto de su ficha"
        : Destino is { } con ? "Se enviaría a " + string.Join(", ", con.Para) : "Sin enviar";

    public bool Marcado
    {
        get => _marcado;
        set { if (Fijar(ref _marcado, value)) alMarcar(); }
    }

    internal void FijarMarca(bool valor) => Fijar(ref _marcado, valor, nameof(Marcado));
}

/// <summary>
/// Pantalla Contabilidad › Certificados (contabilidad/modelos-tributarios/certificados; maqueta validada sources/maquetas/Certificados): los seis
/// tipos a la izquierda con sus contadores y el estado de su modelo; a la derecha, la franja de avisos, los filtros por estado y la búsqueda, y la
/// tabla de terceros con selección normal de Windows y el total del tipo. Las acciones van en el menú contextual (y en el botón «⋯» de cada
/// fila); doble clic abre el documento. En la cabecera, «Generar los pendientes…» y Actualizar.
/// </summary>
public sealed class CertificadosVM : ModeloVista, IPestanaTrabajo
{
    private readonly ContextoCertificados _ctx;
    private readonly IDialogosCertificados _dialogos;
    private readonly Action? _alCerrar;
    private object? _vista;
    private bool _ocupado;
    private EstadoVista _estado = EstadoVista.Cargando;
    private string _mensajeEstado = "";
    private string _filtro = "Todos";
    private string _busqueda = "";
    private string _progreso = "";
    private TipoCertificadoVM? _tipo;
    private ListaCertificados? _lista;
    private IReadOnlyDictionary<int, DestinoCertificados> _destinos = new Dictionary<int, DestinoCertificados>();
    private readonly List<FilaCertificadoVM> _todas = [];
    private int? _terceroPendiente;

    public CertificadosVM(ContextoCertificados ctx, IDialogosCertificados dialogos, Action? alCerrar = null)
    {
        _ctx = ctx;
        _dialogos = dialogos;
        _alCerrar = alCerrar;
        Tipos.Add(new TipoCertificadoVM(null, "∑", "Todos", "Todos los tipos del ejercicio"));
        foreach (var d in DefinicionCertificado.Todas) Tipos.Add(new TipoCertificadoVM(d.Tipo, ((byte)d.Tipo).ToString(System.Globalization.CultureInfo.InvariantCulture), d.Nombre, d.Descripcion));
        _tipo = Tipos[0];
        RefrescarCommand = new ComandoDelegado(() => _ = CargarAsync(), () => !_ocupado);
        GenerarPendientesCommand = new ComandoDelegado(() => _ = GenerarPendientesAsync(), () => !_ocupado && (_lista?.Pendientes.Count ?? 0) > 0);
        IrAlModeloCommand = new ComandoDelegado(() => { if (ModeloDelTipo is { } m) _ctx.AbrirModelo?.Invoke(m); }, () => ModeloDelTipo is not null && _ctx.AbrirModelo is not null);
        VerCommand = new ComandoDelegado(() => { if (Marcados is [var f]) _ = VerAsync(f); }, () => Marcados.Count == 1);
    }

    // ---------- pestaña ----------
    public string Titulo => "Certificados";
    public string Ayuda => $"Certificados para terceros de {_ctx.RazonSocial} · {_ctx.Trabajo.Ejercicio}";
    public string Icono => "doc";
    public bool TieneCambios => false;
    public bool GuardadoFallido => false;
    public object Vista => _vista ??= new PantallaCertificados { DataContext = this };
    public IReadOnlyList<string> DescribirCambios() => [];
    public Task<bool> GuardarAsync() => Task.FromResult(true);
    public void Descartar() { }
    public void AlCerrar() => _alCerrar?.Invoke();

    // ---------- comandos ----------
    public ICommand RefrescarCommand { get; }
    public ICommand GenerarPendientesCommand { get; }
    public ICommand IrAlModeloCommand { get; }
    public ICommand VerCommand { get; }

    // ---------- estado ----------
    public string Subtitulo => $"{_ctx.RazonSocial} · Ejercicio {_ctx.Trabajo.Ejercicio}";
    public EstadoVista Estado { get => _estado; private set => Fijar(ref _estado, value); }
    public string MensajeEstado { get => _mensajeEstado; private set => Fijar(ref _mensajeEstado, value); }
    public bool Ocupado { get => _ocupado; private set { if (Fijar(ref _ocupado, value)) CommandManager.InvalidateRequerySuggested(); } }
    public string Progreso { get => _progreso; private set => Fijar(ref _progreso, value); }

    public ObservableCollection<TipoCertificadoVM> Tipos { get; } = [];
    public ObservableCollection<FilaCertificadoVM> Filas { get; } = [];

    public TipoCertificadoVM? TipoSeleccionado
    {
        get => _tipo;
        set { if (value is not null && Fijar(ref _tipo, value)) { Rellenar(); AvisarCabecera(); } }
    }

    private TipoCertificado? Tipo => _tipo?.Tipo;
    private DefinicionCertificado? Definicion => Tipo is { } t ? DefinicionCertificado.De(t) : null;
    private string? ModeloDelTipo => Definicion?.Modelo;
    public bool EsTodos => Tipo is null;
    public string TituloTabla => Definicion?.Nombre ?? "Todos los certificados";
    public string TextoTabla => $"{Formatos.Plural(Filas.Count, "documento", "documentos")} · ejercicio {_ctx.Trabajo.Ejercicio}";
    public string CabeceraImporte => Definicion?.ColumnaImporte ?? "Importe";
    public string CabeceraRetencion => Definicion is null ? "Retención" : Definicion.ColumnaRetencion ?? "";
    public bool ConRetencion => Definicion is null || Definicion.ColumnaRetencion is not null;
    public bool HayTotal => Definicion is not null && Filas.Count > 0;
    public string TotalImporte => Formatos.Importe(Filas.Sum(f => f.Calculado.Importe));
    public string TotalRetencion => ConRetencion ? Formatos.Importe(Filas.Sum(f => f.Calculado.Retencion ?? 0m)) : "";
    public string NotaTotal => Definicion?.NotaTotal ?? "";
    public bool SinFilas => _lista is not null && Filas.Count == 0;

    /// <summary>Franja de avisos: el estado del modelo del tipo (o de todos) y, en el 347 y los inquilinos, qué es el documento.</summary>
    public string Aviso
    {
        get
        {
            if (_lista is null) return "";
            if (Tipo is { } t) return _lista.Tipos[t].Aviso;
            var definitivos = _lista.Tipos.Values.Count(x => x.SaleDefinitivo);
            return definitivos == _lista.Tipos.Count
                ? $"Los modelos 190, 180, 193 y 347 de {_ctx.Trabajo.Ejercicio} están presentados y el ejercicio ha terminado: lo que se genere ahora sale como definitivo."
                : definitivos == 0
                    ? $"Los modelos anuales de {_ctx.Trabajo.Ejercicio} aún no están presentados y el ejercicio no ha terminado: lo que se genere ahora sale marcado como BORRADOR."
                    : "Unos tipos salen ya como definitivos y otros como BORRADOR: elige un tipo a la izquierda para ver el estado de su modelo.";
        }
    }
    public bool AvisoEsBorrador => _lista is not null && (Tipo is { } t ? !_lista.Tipos[t].SaleDefinitivo : _lista.Tipos.Values.Any(x => !x.SaleDefinitivo));
    public bool AvisoEsDefinitivo => _lista is not null && !AvisoEsBorrador;
    public bool HayIrAlModelo => ModeloDelTipo is not null && AvisoEsBorrador;
    public string TextoIrAlModelo => ModeloDelTipo is { } m ? $"Ir al modelo {m}" : "";
    public string Explicacion => Tipo switch
    {
        TipoCertificado.Operaciones347 => "Sirve para contrastar los importes con cada cliente o proveedor antes de presentar el 347: el correo les pide que confirmen o indiquen su cifra.",
        TipoCertificado.Inquilinos => "No es un certificado: es la relación de las facturas de alquiler con retención emitidas al inquilino en el año, con la retenida en cada una; " +
            "las que no llevan retención no entran. Recoge lo facturado, no lo cobrado. Solo entran las actividades marcadas para ello en Catálogos › Actividades (IVA)" + ActividadesMarcadas + ".",
        TipoCertificado.Empadronamiento => "Certificado de alquiler para que el arrendatario se empadrone en la vivienda: una fila por arrendatario de cada contrato vigente en el año. " +
            "Sale con todos los arrendatarios del contrato y la fecha del día; generarlo desde una fila lo deja generado para todos. No entra en «Generar los pendientes». " +
            "También se saca desde la ficha del contrato (Ventas › Contratos).",
        _ => "",
    };
    public bool HayExplicacion => Explicacion.Length > 0;
    private string _actividadesMarcadas = "";
    private string ActividadesMarcadas => _actividadesMarcadas;

    public string TextoPendientes => (_lista?.Pendientes.Count ?? 0) is var n and > 0 ? $"Generar los pendientes ({n})…" : "Todo generado";

    public string Filtro
    {
        get => _filtro;
        set { if (Fijar(ref _filtro, value)) { Avisar(nameof(FiltroTodos), nameof(FiltroSinGenerar), nameof(FiltroBorrador), nameof(FiltroDefinitivo), nameof(FiltroSinEnviar), nameof(FiltroConErrores)); Rellenar(); } }
    }

    public bool FiltroTodos { get => _filtro == "Todos"; set { if (value) Filtro = "Todos"; } }
    public bool FiltroSinGenerar { get => _filtro == "SinGenerar"; set { if (value) Filtro = "SinGenerar"; } }
    public bool FiltroBorrador { get => _filtro == "Borrador"; set { if (value) Filtro = "Borrador"; } }
    public bool FiltroDefinitivo { get => _filtro == "Definitivo"; set { if (value) Filtro = "Definitivo"; } }
    public bool FiltroSinEnviar { get => _filtro == "SinEnviar"; set { if (value) Filtro = "SinEnviar"; } }
    public bool FiltroConErrores { get => _filtro == "ConErrores"; set { if (value) Filtro = "ConErrores"; } }
    /// <summary>Cuántos del tipo elegido tienen algo que corregir: el texto del filtro «Con errores».</summary>
    public string TextoConErrores => _todas.Count(f => (Tipo is null || f.Fila.Tipo == Tipo) && f.ConErrores) is var n and > 0 ? $"Con errores ({n})" : "Con errores";

    public string Busqueda
    {
        get => _busqueda;
        set { if (Fijar(ref _busqueda, value ?? "")) Rellenar(); }
    }

    public ICommand QuitarFiltroCommand => new ComandoDelegado(() => { Busqueda = ""; Filtro = "Todos"; });

    private void AvisarCabecera() => Avisar(nameof(EsTodos), nameof(TituloTabla), nameof(TextoTabla), nameof(CabeceraImporte), nameof(CabeceraRetencion), nameof(ConRetencion),
        nameof(HayTotal), nameof(TotalImporte), nameof(TotalRetencion), nameof(NotaTotal), nameof(Aviso), nameof(AvisoEsBorrador), nameof(AvisoEsDefinitivo), nameof(HayIrAlModelo),
        nameof(TextoIrAlModelo), nameof(Explicacion), nameof(HayExplicacion), nameof(TextoPendientes), nameof(SinFilas), nameof(TextoSeleccion));

    // ---------- carga ----------

    /// <summary>Abre la pantalla con las filas de un tercero seleccionadas (desde su ficha).</summary>
    public void MostrarTercero(int idTercero)
    {
        _terceroPendiente = idTercero;
        if (_lista is not null) SeleccionarTercero();
    }

    private void SeleccionarTercero()
    {
        if (_terceroPendiente is not int id) return;
        _terceroPendiente = null;
        _busqueda = "";
        _filtro = "Todos";
        _tipo = Tipos[0];
        Avisar(nameof(Busqueda), nameof(TipoSeleccionado), nameof(Filtro), nameof(FiltroTodos), nameof(FiltroSinGenerar), nameof(FiltroBorrador), nameof(FiltroDefinitivo), nameof(FiltroSinEnviar), nameof(FiltroConErrores));
        Rellenar();
        foreach (var f in Filas) f.FijarMarca(f.Calculado.IdTercero == id);
        AlMarcar();
        AvisarCabecera();
    }

    public async Task CargarAsync()
    {
        if (Ocupado) return;
        Ocupado = true;
        if (_lista is null) Estado = EstadoVista.Cargando;
        Progreso = "Calculando los modelos 190, 180, 193 y 347 y las facturas de los inquilinos…";
        var marcados = new HashSet<(TipoCertificado, string, string)>(Marcados.Select(f => (f.Fila.Tipo, f.Calculado.Nif, f.Calculado.Clave)));
        try
        {
            await _ctx.Servicio.RegistrarPendientesAsync(_ctx.Trabajo);
            _lista = await _ctx.Servicio.ListarAsync(_ctx.Trabajo);
            _destinos = await _ctx.Servicio.DestinosAsync(_lista.Filas.Where(f => f.Calculado.IdTercero is not null).Select(f => f.Calculado.IdTercero!.Value));
            _actividadesMarcadas = await _ctx.Servicio.ActividadesMarcadasAsync(_ctx.Trabajo.IdSociedad) is { Count: > 0 } a ? "; hoy, " + string.Join(", ", a) : "; hoy no hay ninguna marcada";
            _todas.Clear();
            foreach (var f in _lista.Filas)
            {
                var vm = new FilaCertificadoVM(f, f.Calculado.IdTercero is int id ? _destinos.GetValueOrDefault(id) : null, _lista.Tipos[f.Tipo].SaleDefinitivo, AlMarcar);
                if (marcados.Contains((f.Tipo, f.Calculado.Nif, f.Calculado.Clave))) vm.FijarMarca(true);
                _todas.Add(vm);
            }
            foreach (var t in Tipos)
            {
                t.Contar([.. _lista.Filas.Where(f => t.Tipo is null || f.Tipo == t.Tipo)]);
                t.EstadoModelo = t.Tipo is { } tipo ? _lista.Tipos[tipo].TextoModelo
                    : _lista.Tipos.Values.All(x => x.SaleDefinitivo) ? "Modelos presentados" : "Modelos anuales sin presentar";
            }
            Rellenar();
            Estado = EstadoVista.Contenido;
            SeleccionarTercero();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Estado = _lista is null ? EstadoVista.Error : EstadoVista.Contenido;
            MensajeEstado = FallosLectura.Leer(ex, "calcular los certificados", "Actualizar");
            if (_lista is not null) _ctx.Avisar(MensajeEstado);
        }
        finally
        {
            Progreso = "";
            Ocupado = false;
            AvisarCabecera();
        }
    }

    private void Rellenar()
    {
        var q = _busqueda.Trim();
        var visibles = _todas.Where(f => (Tipo is null || f.Fila.Tipo == Tipo)
            && _filtro switch
            {
                "SinGenerar" => f.Fila.Estado == EstadoCertificado.SinGenerar,
                "Borrador" => f.Fila.Estado is EstadoCertificado.Borrador or EstadoCertificado.Desactualizado,
                "Definitivo" => f.Fila.Estado == EstadoCertificado.Definitivo,
                "SinEnviar" => f.Fila.FechaEnvio is null,
                "ConErrores" => f.ConErrores,
                _ => true,
            }
            && (q.Length == 0 || f.Tercero.Contains(q, StringComparison.CurrentCultureIgnoreCase) || f.Nif.Contains(q.Replace("-", "").Replace(" ", ""), StringComparison.OrdinalIgnoreCase)));
        Filas.Clear();
        foreach (var f in visibles) Filas.Add(f);
        foreach (var f in _todas.Where(f => f.Marcado && !Filas.Contains(f))) f.FijarMarca(false);
        Avisar(nameof(TextoConErrores));
        AvisarCabecera();
    }

    // ---------- selección y menú ----------

    private void AlMarcar()
    {
        Avisar(nameof(TextoSeleccion));
        CommandManager.InvalidateRequerySuggested();
    }

    public IReadOnlyList<FilaCertificadoVM> Marcados => [.. Filas.Where(f => f.Marcado)];
    public bool HayMarcados => Filas.Any(f => f.Marcado);
    public string TextoSeleccion => Marcados.Count switch
    {
        0 => "Selecciona uno o varios terceros (Ctrl o Mayús + clic para varios) y usa el clic derecho (o «⋯») para ver, generar o enviar sus documentos; doble clic abre el documento.",
        1 => $"Seleccionado: {Marcados[0].Tercero}. Clic derecho o «⋯» para sus acciones.",
        var n => $"{n} seleccionados. Clic derecho para sus acciones en bloque.",
    };

    /// <summary>Con el clic derecho o «⋯» sobre una fila no seleccionada, se queda ella sola seleccionada.</summary>
    public void PrepararMenu(FilaCertificadoVM? fila)
    {
        if (fila is null || fila.Marcado) return;
        foreach (var f in Filas) f.FijarMarca(false);
        fila.FijarMarca(true);
        AlMarcar();
    }

    public string CabeceraMenu => Marcados is [var uno] ? uno.Tercero : $"{Marcados.Count} seleccionados";

    public IReadOnlyList<OpcionMenuVM> OpcionesMenu()
    {
        var m = Marcados;
        if (m.Count == 0) return [];
        var uno = m.Count == 1 ? m[0] : null;
        var generables = m.Where(f => !f.Fila.YaNoSale).ToList();
        var generados = generables.Count(f => f.Fila.Generado);
        var definitivo = _lista is not null && generables.Count > 0 && generables.All(f => _lista.Tipos[f.Fila.Tipo].SaleDefinitivo);
        var conEmail = m.Count(f => !f.SinEmail && !f.Fila.YaNoSale);
        var textoGenerar = generados == generables.Count && generables.Count > 0 ? "Volver a generar" : generados > 0 ? "Generar y volver a generar" : "Generar";
        return
        [
            new(uno is { Fila.Generado: false } ? "Vista previa" : "Ver el documento",
                uno is null ? "Solo con uno seleccionado" : uno.Fila.Generado ? "Abre el PDF guardado" : "Cómo saldría ahora; no se guarda",
                uno is not null && !(uno.Fila.YaNoSale && !uno.Fila.Generado), new ComandoDelegado(() => _ = VerAsync(uno!))),
            new(textoGenerar + (m.Count > 1 ? $" ({generables.Count})" : ""),
                generables.Count == 0 ? "Ya no salen en su modelo: no hay nada que generar" : $"Saldrá{(generables.Count == 1 ? "" : "n")} como {(definitivo ? "definitivo" : "borrador")}; se guarda en Documentos",
                generables.Count > 0 && _ctx.HtmlAPdf is not null, new ComandoDelegado(() => _ = GenerarAsync(generables))),
            Firmar(m),
            new("Enviar por correo…",
                conEmail == 0 ? (m.Count == 1 ? "El tercero no tiene email en su ficha" : "Ninguno tiene email en su ficha") : conEmail < m.Count ? $"{m.Count - conEmail} sin email no se envían" : null,
                conEmail > 0 && _ctx.EnviarLote is not null, new ComandoDelegado(() => _ = EnviarAsync(m))),
            .. (_ctx.WhatsApp is null ? Array.Empty<OpcionMenuVM>() :
            [
                new("Enviar por WhatsApp…",
                    uno is null ? "Solo con uno seleccionado" : uno.Calculado.IdTercero is null ? "Este NIF no tiene ficha de tercero"
                        : uno.Fila.Tipo == TipoCertificado.Empadronamiento && !uno.Fila.Generado ? "Lo genera con la fecha de hoy y lo manda al móvil con la casilla WhatsApp del arrendatario"
                        : !uno.Fila.Generado ? "Genéralo antes (Generar)" : "Manda el PDF al móvil con la casilla WhatsApp del tercero",
                    uno is { Calculado.IdTercero: not null, Fila.YaNoSale: false } && (uno.Fila.Generado || uno.Fila.Tipo == TipoCertificado.Empadronamiento),
                    new ComandoDelegado(() => _ = EnviarWhatsAppAsync(uno!))),
            ]),
            new("", null, false, null, Separador: true),
            new("Ver de dónde salen los importes", uno is null ? "Solo con uno seleccionado" : null, uno is not null, new ComandoDelegado(() => Origen(uno!))),
            new("Abrir en Documentos", uno is { Fila.Generado: false } ? "Aún no se ha generado" : uno is null ? "Solo con uno seleccionado" : null,
                uno is { Fila.Generado: true } && _ctx.AbrirDocumento is not null, new ComandoDelegado(() => _ctx.AbrirDocumento!(uno!.Fila.IdDocumento!.Value))),
            new("Abrir la ficha del tercero", uno is { Calculado.IdTercero: null } ? "Este NIF no tiene ficha de tercero" : uno is null ? "Solo con uno seleccionado" : null,
                uno is { Calculado.IdTercero: not null } && _ctx.AbrirFicha is not null, new ComandoDelegado(() => _ctx.AbrirFicha!(uno!.Calculado.IdTercero!.Value, null))),
        ];
    }

    /// <summary>«Firmar» (firma-digital-pdf): los definitivos al día ya generados de los tipos que certifican y sin firmar.</summary>
    private OpcionMenuVM Firmar(IReadOnlyList<FilaCertificadoVM> m)
    {
        var firmables = m.Where(PuedeFirmarse).ToList();
        string? motivo = firmables.Count > 0 ? (firmables.Count < m.Count ? $"Firma {firmables.Count}; {m.Count - firmables.Count} no se pueden firmar (se dice por qué)"
                : "Firma el PDF con el certificado de la empresa y lo guarda como versión nueva en Documentos")
            : m.All(f => !FirmaCertificados.SeFirma(f.Fila.Tipo)) ? "La relación de los inquilinos y las operaciones del 347 no se firman"
            : m.All(f => f.Fila.Firmado) ? (m.Count == 1 ? "Ya está firmado" : "Ya están firmados")
            : m.Any(f => !f.Fila.Generado) ? "Genéralo antes; los borradores no se firman"
            : "Solo se firman los definitivos al día (no los borradores ni los desactualizados)";
        return new("Firmar" + (m.Count > 1 ? $" ({firmables.Count})" : ""), motivo, firmables.Count > 0, new ComandoDelegado(() => _ = FirmarAsync(m)));
    }

    private static bool PuedeFirmarse(FilaCertificadoVM f) =>
        FirmaCertificados.SeFirma(f.Fila.Tipo) && f.Fila.Generado && f.Fila.Definitivo && !f.Fila.Firmado && !f.Fila.YaNoSale && f.Fila.Estado == EstadoCertificado.Definitivo;

    /// <summary>Errores del certificado de la empresa: valen para todos, así que se para al primero.</summary>
    private static bool ErrorDelCertificado(Error e) =>
        e.Codigo is "Firma.SinCertificado" or "Firma.CertificadoNoInstalado" or "Firma.CertificadoCaducado" or "Firma.CertificadoNoVigente" or "Firma.ClaveNoDisponible" or "Firma.AlmacenCertificados";

    /// <summary>
    /// «Firmar»: firma los elegidos que se pueden firmar y guarda cada uno como versión nueva en Documentos; de los demás dice por qué no. Si falla el
    /// certificado de la empresa, para y lo dice una vez.
    /// </summary>
    public async Task FirmarAsync(IReadOnlyList<FilaCertificadoVM> filas)
    {
        if (Ocupado || filas.Count == 0) return;
        Ocupado = true;
        var errores = new List<Error>();
        var firmados = 0;
        var hechos = new HashSet<int>();
        try
        {
            for (var i = 0; i < filas.Count; i++)
            {
                // Los arrendatarios de un mismo contrato comparten el documento: se firma una vez.
                if (filas[i].Fila.IdDocumento is int doc && hechos.Contains(doc)) continue;
                Progreso = $"Firmando {i + 1} de {filas.Count}: {filas[i].Tercero}…";
                var r = await _ctx.Servicio.FirmarAsync(_ctx.Trabajo, filas[i].Fila, _ctx.Actor);
                if (r.EsCorrecto) { firmados++; hechos.Add(r.Valor.IdDocumento); continue; }
                errores.AddRange(r.Errores);
                if (r.Errores.Any(ErrorDelCertificado)) break;
            }
        }
        finally
        {
            Progreso = "";
            Ocupado = false;
        }
        if (firmados > 0)
            _ctx.Avisar($"{Formatos.Plural(firmados, "documento firmado", "documentos firmados")} electrónicamente y guardado{(firmados == 1 ? "" : "s")} como versión nueva en Documentos.");
        if (errores.Count > 0) _dialogos.MostrarErrores(firmados == 0 ? "No se ha firmado nada" : $"No se han podido firmar {errores.Count}", errores);
        await CargarAsync();
    }

    // ---------- acciones ----------

    /// <summary>Doble clic o «Ver el documento»: el PDF guardado; sin generar, la vista previa (un PDF temporal que no se guarda).</summary>
    public async Task VerAsync(FilaCertificadoVM fila)
    {
        try
        {
            if (fila.Fila.IdDocumento is int doc)
            {
                var ruta = await _ctx.Servicio.RutaAsync(doc);
                if (ruta is null || !File.Exists(ruta))
                {
                    _dialogos.MostrarErrores("Ver el documento", [new Error("Certificados.SinFichero", "No encuentro el PDF guardado.", $"{fila.Calculado.Definicion.Documento} de {fila.Tercero}",
                        ruta is null ? "El documento no tiene ninguna versión." : $"No está el fichero {ruta}.", "Vuelve a generarlo (clic derecho › Volver a generar).")]);
                    return;
                }
                _ctx.AbrirFichero?.Invoke(ruta);
                return;
            }
            if (fila.Fila.YaNoSale || _ctx.HtmlAPdf is null || _lista is null) return;
            Progreso = "Preparando la vista previa…";
            var html = await _ctx.Servicio.HtmlAsync(_ctx.Trabajo, fila.Calculado, _lista.Tipos[fila.Fila.Tipo].SaleDefinitivo);
            var pdf = await Task.Run(() => _ctx.HtmlAPdf(html));
            var carpeta = Path.Combine(Path.GetTempPath(), "ProContaVF", "Vista previa certificados");
            Directory.CreateDirectory(carpeta);
            var destino = Path.Combine(carpeta, "Vista previa - " + string.Concat(DocumentoCertificado.NombreFichero(fila.Calculado, _ctx.Trabajo.Ejercicio).Split(Path.GetInvalidFileNameChars())));
            await File.WriteAllBytesAsync(destino, pdf);
            _ctx.AbrirFichero?.Invoke(destino);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            _dialogos.MostrarErrores("Ver el documento", [new Error("Certificados.Ver", "No he podido abrir el documento.", fila.Tercero, FallosLectura.CausaFichero(ex), "Vuelve a intentarlo; si se repite, copia el detalle y avisa a soporte.", ex.ToString())]);
        }
        finally { Progreso = ""; }
    }

    /// <summary>«Ver» desde la ficha del tercero, con la lista que ya ha calculado el botón.</summary>
    internal async Task VerConListaAsync(ListaCertificados lista, FilaCertificadoVM fila)
    {
        _lista = lista;
        await VerAsync(fila);
    }

    /// <summary>Genera los elegidos con los importes de hoy y los guarda en Documentos; los errores, juntos al final.</summary>
    public async Task GenerarAsync(IReadOnlyList<FilaCertificadoVM> filas)
    {
        if (Ocupado || _lista is null || _ctx.HtmlAPdf is null || filas.Count == 0) return;
        Ocupado = true;
        var errores = new List<Error>();
        int definitivos = 0, borradores = 0, firmados = 0;
        try
        {
            for (var i = 0; i < filas.Count; i++)
            {
                Progreso = $"Generando {i + 1} de {filas.Count}: {filas[i].Tercero}…";
                var r = await _ctx.Servicio.GenerarAsync(_ctx.Trabajo, _lista, filas[i].Fila, _ctx.HtmlAPdf, _ctx.Actor);
                if (!r.EsCorrecto)
                {
                    errores.AddRange(r.Errores);
                    // Sin el certificado de la empresa no se puede firmar ninguno: se para y se dice una vez.
                    if (r.Errores.Any(ErrorDelCertificado)) break;
                }
                else if (r.Valor.Definitivo) { definitivos++; if (r.Valor.Firmado) firmados++; }
                else borradores++;
            }
        }
        finally
        {
            Progreso = "";
            Ocupado = false;
        }
        var n = definitivos + borradores;
        if (n > 0)
            _ctx.Avisar($"{Formatos.Plural(n, "documento generado", "documentos generados")} " +
                (borradores == 0 ? "como definitivo" + (n == 1 ? "" : "s") : definitivos == 0 ? "como BORRADOR" : $"({definitivos} definitivos y {borradores} como BORRADOR)") +
                $" y guardado{(n == 1 ? "" : "s")} en Documentos › {_ctx.Trabajo.Ejercicio} › Certificados, vinculado{(n == 1 ? "" : "s")} al tercero y al ejercicio." +
                (firmados == 0 ? "" : firmados == n ? (n == 1 ? " Lleva la firma electrónica." : " Todos llevan la firma electrónica.") : $" {firmados} con firma electrónica."));
        if (errores.Count > 0) _dialogos.MostrarErrores(n == 0 ? "No se ha generado nada" : $"No se han podido generar {errores.Count}", errores);
        await CargarAsync();
    }

    /// <summary>«Generar los pendientes…»: los sin generar, los borradores que ahora salen definitivos y los desactualizados, tras confirmarlo.</summary>
    public async Task GenerarPendientesAsync()
    {
        if (_lista is null || Ocupado) return;
        var pendientes = _lista.Pendientes;
        if (pendientes.Count == 0) return;
        var borradores = pendientes.Count(f => !_lista.Tipos[f.Tipo].SaleDefinitivo);
        var detalles = pendientes.GroupBy(f => f.Tipo).Select(g => $"{DefinicionCertificado.De(g.Key).Nombre}: {g.Count()}").ToList();
        var r = _dialogos.Preguntar("Generar los pendientes",
            $"Se generan {Formatos.Plural(pendientes.Count, "documento", "documentos")} (los sin generar, los desactualizados y los borradores que ahora pueden salir definitivos)" +
            (borradores > 0 ? $"; {borradores} saldrán como BORRADOR porque su modelo no está presentado." : ".") + " Se guardan en Documentos, vinculados a cada tercero.",
            detalles,
            new OpcionMensaje("Generar", "Genera y guarda todos los pendientes", Principal: true),
            new OpcionMensaje("Cancelar", "No genera nada", Cancelar: true));
        if (r != 0) return;
        var porClave = _todas.ToDictionary(f => (f.Fila.Tipo, f.Calculado.Nif, f.Calculado.Clave));
        await GenerarAsync([.. pendientes.Select(p => porClave[(p.Tipo, p.Calculado.Nif, p.Calculado.Clave)])]);
    }

    /// <summary>
    /// «Enviar por correo…»: un correo por tercero con solo sus documentos (los sin generar se generan antes); los que no tienen email no se envían
    /// y se dicen. Va por el lote de correo del programa, con su seguimiento; al terminar se anota la fecha de envío.
    /// </summary>
    public async Task EnviarAsync(IReadOnlyList<FilaCertificadoVM> filas)
    {
        if (_lista is null || Ocupado || _ctx.EnviarLote is null || _ctx.HtmlAPdf is null) return;
        var lista = _lista;
        var validas = filas.Where(f => !f.Fila.YaNoSale).ToList();
        var conEmail = validas.Where(f => !f.SinEmail).ToList();
        var grupos = conEmail.GroupBy(f => f.Calculado.IdTercero!.Value).ToList();
        var solo347 = conEmail.Count > 0 && conEmail.All(f => f.Fila.Tipo == TipoCertificado.Operaciones347);
        var soloEmpadronamiento = conEmail.Count > 0 && conEmail.All(f => f.Fila.Tipo == TipoCertificado.Empadronamiento);
        var (asunto, texto) = soloEmpadronamiento ? ServicioCertificados.PlantillaEmpadronamiento(_ctx.RazonSocial) : ServicioCertificados.Plantilla(solo347, _ctx.Trabajo.Ejercicio, _ctx.RazonSocial);
        string Como(FilaCertificadoVM f) => (f.Fila.Estado switch
        {
            EstadoCertificado.SinGenerar or EstadoCertificado.Desactualizado => lista.Tipos[f.Fila.Tipo].SaleDefinitivo ? "Se genera ahora (definitivo)" : "Se genera ahora (borrador)",
            EstadoCertificado.Definitivo => "Definitivo",
            _ => "Borrador",
        }) + (f.Fila.FechaEnvio is DateTime e ? $" · ya enviado el {e:dd/MM/yyyy}" : "")
            + (f.Calculado.Nota347 is not null ? $" · {f.Calculado.Avisos[0].Corto}: no irá en el 347 hasta corregirlo" : "");
        var datos = new DatosEnvioCertificados(
            [.. validas.Select(f => new FilaEnvioCertificado(f.Tercero, f.Calculado.Definicion.Documento, f.SinEmail ? "" : string.Join(", ", f.Destino!.Para),
                f.SinEmail ? (f.Calculado.IdTercero is null ? "Sin ficha: no se envía" : $"{f.Destino?.Motivo ?? "Sin email"}: no se envía") : Como(f), f.Calculado.IdTercero, f.SinEmail))],
            grupos.Count,
            conEmail.Count(f => f.Fila.Estado is EstadoCertificado.Borrador || (f.Fila.Estado is EstadoCertificado.SinGenerar or EstadoCertificado.Desactualizado && !lista.Tipos[f.Fila.Tipo].SaleDefinitivo)),
            validas.Count(f => f.SinEmail),
            conEmail.Count(f => f.Fila.Estado is EstadoCertificado.SinGenerar or EstadoCertificado.Desactualizado),
            asunto, texto);
        if (_dialogos.ConfirmarEnvio(datos, id => _ctx.AbrirFicha?.Invoke(id, "Tercero")) is not { } elegido || grupos.Count == 0) return;
        Ocupado = true;
        try
        {
            Progreso = $"Preparando {Formatos.Plural(grupos.Count, "correo", "correos")}…";
            var mensajes = grupos.Select(g =>
            {
                var del = g.Select(f => f.Fila).ToList();
                var destino = g.First().Destino!;
                return (Referencia: g.First().Tercero,
                    Preparar: (Func<Task<Resultado<CorreoCertificados>>>)(() =>
                        _ctx.Servicio.PrepararCorreoAsync(_ctx.Trabajo, lista, del, destino, elegido.Asunto, elegido.Texto, _ctx.HtmlAPdf, _ctx.Actor)));
            }).ToList();
            await _ctx.EnviarLote($"Certificados {_ctx.Trabajo.Ejercicio} ({Formatos.Plural(grupos.Count, "tercero", "terceros")})", mensajes);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            _dialogos.MostrarErrores("Enviar por correo", [new Error("Certificados.Envio", "No he podido terminar el envío.", null, "Ha fallado algo al preparar o encolar los correos.",
                "Mira en Correo › Seguimiento de lotes qué ha salido y repite el envío de los que falten.", ex.ToString())]);
        }
        finally
        {
            Progreso = "";
            Ocupado = false;
        }
        await CargarAsync();
    }

    /// <summary>«Enviar por WhatsApp…»: el PDF guardado del documento, en la cabecera de una plantilla con documento (integraciones/whatsapp E4).</summary>
    public async Task EnviarWhatsAppAsync(FilaCertificadoVM fila)
    {
        if (_ctx.WhatsApp is null || fila.Calculado.IdTercero is not int idTercero) return;
        int? generado = null;
        if (fila.Fila.Tipo == TipoCertificado.Empadronamiento && (!fila.Fila.Generado || fila.Fila.Estado == EstadoCertificado.Desactualizado) && _lista is not null && _ctx.HtmlAPdf is not null)
        {
            // El de empadronamiento se genera al pedirlo, con la fecha del día.
            var g = await _ctx.Servicio.GenerarAsync(_ctx.Trabajo, _lista, fila.Fila, _ctx.HtmlAPdf, _ctx.Actor);
            if (!g.EsCorrecto) { _dialogos.MostrarErrores("No he podido generar el certificado de empadronamiento", g.Errores); return; }
            generado = g.Valor.IdDocumento;
        }
        if ((generado ?? fila.Fila.IdDocumento) is not int doc) return;
        var documento = fila.Calculado.Definicion.Documento;
        var ruta = await _ctx.Servicio.RutaAsync(doc);
        if (ruta is null || !File.Exists(ruta))
        {
            _dialogos.MostrarErrores("Enviar por WhatsApp", [new Error("Certificados.SinFichero", "No encuentro el PDF guardado.", $"{documento} de {fila.Tercero}",
                ruta is null ? "El documento no tiene ninguna versión." : $"No está el fichero {ruta}.", "Vuelve a generarlo (clic derecho › Volver a generar).")]);
            return;
        }
        var ejercicio = _ctx.Trabajo.Ejercicio.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var enviado = await _ctx.WhatsApp.EnviarDocumentoAsync(new ProConta.UI.Base.Envios.DocumentoEnvio(idTercero, fila.Tercero, ruta, Path.GetFileName(ruta),
            fila.Fila.Tipo == TipoCertificado.Empadronamiento ? "el certificado de empadronamiento"
                : $"el {documento.ToLower(System.Globalization.CultureInfo.GetCultureInfo("es-ES"))} de {ejercicio}",
            fila.Fila.Tipo == TipoCertificado.Empadronamiento ? "CertificadoEmpadronamiento" : "Certificado",
            fila.Fila.Tipo == TipoCertificado.Empadronamiento ? int.Parse(fila.Calculado.Clave, System.Globalization.CultureInfo.InvariantCulture) : fila.Fila.IdCertificadoTercero)
        {
            IdDocumento = doc,
            Sugerencias = new Dictionary<string, string>
            {
                ["nombre"] = fila.Tercero, ["cliente"] = fila.Tercero, ["documento"] = documento, ["certificado"] = documento, ["ejercicio"] = ejercicio, ["anio"] = ejercicio,
                ["año"] = ejercicio, ["empresa"] = _ctx.RazonSocial,
            },
        });
        if (enviado) _ctx.Avisar($"{documento} de {fila.Tercero} enviado por WhatsApp.");
        if (generado is not null) await CargarAsync();
    }

    /// <summary>«Ver de dónde salen los importes»: de qué registro del modelo (o de qué facturas) sale, con el botón para abrirlo.</summary>
    public void Origen(FilaCertificadoVM fila)
    {
        var d = fila.Calculado.Definicion;
        var detalle = d.Modelo is { } m
            ? $"El documento no calcula nada por su cuenta: usa los mismos importes que el modelo {m}, que se puede abrir para ver el registro de este tercero."
            : "El documento no calcula nada por su cuenta: suma las facturas de venta con retención de las actividades marcadas, las mismas que se ven en la pestaña Ventas de la ficha del tercero.";
        var puedeAbrir = d.Modelo is not null ? _ctx.AbrirModelo is not null : fila.Calculado.IdTercero is not null && _ctx.AbrirFicha is not null;
        var r = _dialogos.Preguntar("De dónde salen los importes", $"{fila.Tercero} · {d.Nombre}. {d.Origen}", [detalle],
            puedeAbrir
                ? [new OpcionMensaje("Abrir el detalle", d.Modelo is { } mm ? $"Abre el modelo {mm} en Modelos tributarios" : "Abre la ficha del tercero en la pestaña Ventas", Principal: true),
                   new OpcionMensaje("Cerrar", "Cierra este mensaje", Cancelar: true)]
                : [new OpcionMensaje("Cerrar", "Cierra este mensaje", Principal: true)]);
        if (!puedeAbrir || r != 0) return;
        if (d.Modelo is { } modelo) _ctx.AbrirModelo!(modelo);
        else _ctx.AbrirFicha!(fila.Calculado.IdTercero!.Value, "Ventas");
    }
}
