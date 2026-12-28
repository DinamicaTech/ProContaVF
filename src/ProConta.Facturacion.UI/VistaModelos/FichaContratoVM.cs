using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Input;
using System.Windows.Threading;
using ProConta.Facturacion.Contratos;
using ProConta.Nucleo.Resultados;
using ProConta.Seguridad.Permisos;
using ProConta.Terceros;
using ProConta.Terceros.Busqueda;
using ProConta.UI.Base.Comandos;
using ProConta.UI.Base.Contenedor;
using ProConta.UI.Base.Controles;
using ProConta.UI.Base.Formato;
using ProConta.UI.Base.Modelos;

namespace ProConta.Facturacion.UI.VistaModelos;

/// <summary>Opción de un desplegable con su valor.</summary>
public sealed record OpcionContrato(string Texto, string Valor)
{
    public override string ToString() => Texto;
}

/// <summary>Arrendatario o avalista en la ficha. Una empresa elige quién firma por ella.</summary>
public sealed class PersonaContratoVM : ModeloVista
{
    private readonly FichaContratoVM _ficha;
    private TerceroElegible? _representante;

    internal PersonaContratoVM(FichaContratoVM ficha, string papel, TerceroElegible tercero, IReadOnlySet<int> representantesHabituales, TerceroElegible? representante)
    {
        _ficha = ficha;
        Papel = papel;
        Tercero = tercero;
        _representante = representante;
        QuitarCommand = new ComandoDelegado(() => _ficha.Quitar(this), () => _ficha.PuedeEditar);
        AbrirCommand = new ComandoDelegado(() => _ficha.AbrirTercero(Tercero.Id));
        ElegirRepresentanteCommand = new ComandoDelegado(() => { if (_ficha.BuscarPersona($"Quién firma por {Nombre}", representantesHabituales) is { } r) Representante = r; }, () => _ficha.PuedeEditar);
        QuitarRepresentanteCommand = new ComandoDelegado(() => Representante = null, () => _ficha.PuedeEditar && _representante is not null);
        ElegirEmpresaCommand = new ComandoDelegado(() => { if (_ficha.BuscarEmpresa(Nombre) is { } e) _ficha.RepresentarA(this, e); }, () => _ficha.PuedeEditar);
    }

    public string Papel { get; }
    public TerceroElegible Tercero { get; }
    public string Nombre => Tercero.Nombre;
    public string Detalle => (Tercero.Nif ?? "sin NIF") + (Tercero.EsEmpresa ? " · empresa" : "") + (Papel == PapelesContrato.Arrendatario && !Tercero.EsCliente ? " · sin rol de cliente" : "");
    public bool EsEmpresa => Tercero.EsEmpresa;
    public TerceroElegible? Representante
    {
        get => _representante;
        private set { if (Fijar(ref _representante, value)) { Avisar(nameof(TextoRepresentante)); _ficha.Cambiado(datos: true); } }
    }
    public string TextoRepresentante => _representante?.Rotulo ?? "";
    public ICommand ElegirRepresentanteCommand { get; }
    public ICommand QuitarRepresentanteCommand { get; }
    public ICommand QuitarCommand { get; }
    public ICommand AbrirCommand { get; }

    /// <summary>Una persona física arrendataria puede actuar en representación de una empresa (lo habitual en locales).</summary>
    public bool PuedeRepresentar => Papel == PapelesContrato.Arrendatario && !EsEmpresa;

    /// <summary>Al elegir la empresa, el arrendatario pasa a ser la empresa y esta persona su representante, que firma por ella.</summary>
    public ICommand ElegirEmpresaCommand { get; }

    internal PersonaContrato Modelo => new(Papel, Tercero.Id, EsEmpresa ? _representante?.Id : null);
}

/// <summary>
/// Cláusula del tipo en la pestaña Cláusulas: las opcionales con casilla; fijas y automáticas, informativas. El lápiz la cambia en el tipo y las
/// flechas la mueven dentro de su sección.
/// </summary>
public sealed class ClausulaContratoVM : ModeloVista
{
    private readonly FichaContratoVM _ficha;
    private bool _marcada;
    private bool _sale;

    internal ClausulaContratoVM(FichaContratoVM ficha, ClausulaBiblioteca c, string? nombre = null)
    {
        _ficha = ficha;
        Clausula = c;
        Nombre = nombre ?? c.Nombre;
        EditarCommand = new ComandoDelegado(() => _ficha.EditarClausula(this), () => _ficha.PuedeEditar);
        SubirCommand = new ComandoDelegado(() => _ficha.MoverClausula(this, -1), () => _ficha.PuedeEditar);
        BajarCommand = new ComandoDelegado(() => _ficha.MoverClausula(this, 1), () => _ficha.PuedeEditar);
    }

    public ClausulaBiblioteca Clausula { get; }
    public string Nombre { get; }
    public string Clase => Clausula.EsOpcional ? "OPCIONAL" : Clausula.EsAutomatica ? "AUTO" : "FIJA";
    public bool EsOpcional => Clausula.EsOpcional;
    public string Ayuda => Clausula.EsFija ? "Cláusula fija del tipo: sale siempre"
        : Clausula.EsOpcional ? "Marca o desmarca para este contrato"
        : "Sale sola según los datos del contrato (" + ComposicionContrato.ExplicarCondicion(Clausula.Condicion) + ")";
    public string Explicacion => Clausula.EsAutomatica ? (_sale ? "Sale " : "No sale: solo ") + ComposicionContrato.ExplicarCondicion(Clausula.Condicion) : "";
    public ICommand EditarCommand { get; }
    public ICommand SubirCommand { get; }
    public ICommand BajarCommand { get; }

    /// <summary>Si sale en el documento (en una opcional, su casilla).</summary>
    public bool Marcada
    {
        get => Clausula.EsOpcional ? _marcada : _sale;
        set
        {
            if (!Clausula.EsOpcional || !_ficha.PuedeEditar) { Avisar(); return; }
            if (Fijar(ref _marcada, value)) _ficha.Cambiado();
        }
    }

    internal void Fijar(bool marcada, bool sale)
    {
        _marcada = marcada;
        _sale = sale;
        Avisar(nameof(Marcada), nameof(Explicacion));
    }
}

/// <summary>Cláusula escrita solo para este contrato; se crea y se cambia con el editor de cláusula.</summary>
public sealed class ClausulaPropiaVM : ModeloVista
{
    private readonly FichaContratoVM _ficha;
    private string _nombre;
    private string _texto;

    internal ClausulaPropiaVM(FichaContratoVM ficha, int idBloque, string nombre, string texto)
    {
        _ficha = ficha;
        IdBloque = idBloque;
        _nombre = nombre;
        _texto = texto;
        QuitarCommand = new ComandoDelegado(() => _ficha.QuitarPropia(this), () => _ficha.PuedeEditar);
        EditarCommand = new ComandoDelegado(() => _ficha.EditarPropia(this), () => _ficha.PuedeEditar);
    }

    public int IdBloque { get; internal set; }
    public string Nombre { get => _nombre; internal set => Fijar(ref _nombre, value ?? ""); }
    public string Texto { get => _texto; internal set { if (Fijar(ref _texto, value ?? "")) Avisar(nameof(Extracto)); } }
    public string Extracto => _texto.Replace('\n', ' ') is var t && t.Length > 160 ? t[..160] + "…" : _texto.Replace('\n', ' ');
    public ICommand QuitarCommand { get; }
    public ICommand EditarCommand { get; }
}

/// <summary>
/// Sección de la pestaña Cláusulas: sus cláusulas del tipo, las de cada firmante o avalista y las propias. Las numeradas se renombran, se
/// mueven y, vacías, se eliminan; las del principio (Título, Reunidos, Manifiestan) solo se renombran.
/// </summary>
public sealed class BloqueContratoVM : ModeloVista
{
    internal BloqueContratoVM(FichaContratoVM ficha, BloqueContrato b)
    {
        Bloque = b;
        AnadirPropiaCommand = new ComandoDelegado(() => ficha.AnadirPropia(this), () => ficha.PuedeEditar);
        AnadirClausulaCommand = new ComandoDelegado(() => ficha.AnadirClausulaTipo(this), () => ficha.PuedeEditar);
        RenombrarCommand = new ComandoDelegado(() => ficha.RenombrarSeccion(this), () => ficha.PuedeEditar);
        SubirCommand = new ComandoDelegado(() => ficha.MoverSeccion(this, -1), () => ficha.PuedeEditar && !b.EsEspecial);
        BajarCommand = new ComandoDelegado(() => ficha.MoverSeccion(this, 1), () => ficha.PuedeEditar && !b.EsEspecial);
        EliminarCommand = new ComandoDelegado(() => ficha.EliminarSeccion(this), () => ficha.PuedeEditar && !b.EsEspecial);
    }

    public BloqueContrato Bloque { get; }
    public string Titulo => Bloque.Titulo;
    public bool EsEspecial => Bloque.EsEspecial;
    public bool EsNumerada => !Bloque.EsEspecial;
    public string Ayuda => Bloque.EsEspecial ? "Sección del principio: va siempre delante y sus cláusulas no se numeran" : "Sección numerada: sale con su ordinal si tiene alguna cláusula";
    public ObservableCollection<ClausulaContratoVM> Clausulas { get; } = [];
    public ObservableCollection<ClausulaPropiaVM> Propias { get; } = [];
    public ICommand AnadirPropiaCommand { get; }
    public ICommand AnadirClausulaCommand { get; }
    public ICommand RenombrarCommand { get; }
    public ICommand SubirCommand { get; }
    public ICommand BajarCommand { get; }
    public ICommand EliminarCommand { get; }
}

/// <summary>Dato que falta, con su botón para completarlo donde vive.</summary>
public sealed class FaltaContratoVM(DatoQueFalta falta, ICommand completar)
{
    public DatoQueFalta Falta { get; } = falta;
    public string Etiqueta => Falta.Etiqueta;
    public string Donde => Falta.Donde;
    public string TextoBoton => Falta.Origen == OrigenDato.Contrato ? "Ir al campo" : "Completar…";
    public ICommand CompletarCommand { get; } = completar;
}

/// <summary>
/// Ficha de un contrato de alquiler (facturacion/contratos/ficha-contratos, maqueta v2 de 2026-12-09): pestañas Datos, Cláusulas y Faltan a la
/// izquierda y el documento en vivo a la derecha; al pie, el formato, «Generar documento», «Enviar por correo…», Cancelar y Guardar.
/// </summary>
public sealed partial class FichaContratoVM : ModeloVista, IPestanaTrabajo
{
    private readonly ModuloFacturacion _modulo;
    private readonly ServicioContratos _servicio;
    private readonly DispatcherTimer _temporizador;
    private object? _vista;
    private BibliotecaContratos? _biblioteca;
    private ContratoAlquiler _original = new();
    private DatosContrato? _datos;
    private IReadOnlyList<FormaPagoContrato> _formas = [];
    private IReadOnlyList<TerceroElegible> _terceros = [];
    private IReadOnlyList<ActivoElegible> _activos = [];
    private bool _cargando = true;
    private bool _tieneCambios;
    private bool _guardadoFallido;
    private bool _puedeEditar;
    private int _pestana;
    private bool _resaltar = true;
    private DocumentoContrato? _documento;
    private EstadoVista _estado = EstadoVista.Cargando;
    private string _mensajeEstado = "";

    // Campos
    private TipoContrato? _tipo;
    private ActivoElegible? _activo;
    private string _lugar = "", _firma = "", _inicio = "", _duracion = "", _obligado = "", _preaviso = "", _noProrroga = "", _renta = "", _fianza = "", _garantia = "";
    private string _actividad = "", _ocupantes = "", _juzgado = "", _notas = "";
    private FormaPagoContrato? _forma;
    private OpcionContrato _indice;
    private bool _crearProgramada = true;
    private OpcionContrato _formato;

    internal FichaContratoVM(ModuloFacturacion modulo, ServicioContratos servicio)
    {
        _modulo = modulo;
        _servicio = servicio;
        Indices = [new("IRAV", IndicesContrato.Irav), new("IPC", IndicesContrato.Ipc), new("Sin revisión", IndicesContrato.Ninguno)];
        _indice = Indices[0];
        Formatos_ = [new("PDF", nameof(FormatoContrato.Pdf)), new("Word", nameof(FormatoContrato.Word)), new("PDF y Word", nameof(FormatoContrato.PdfYWord))];
        _formato = Formatos_[0];
        Gastos = ConceptoGasto.Todos.Select(g => new GastoVM(this, g)).ToList();
        _temporizador = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
        _temporizador.Tick += (_, _) => { _temporizador.Stop(); _ = RecomponerAsync(recargarDatos: _pendienteDatos); };

        GuardarCommand = new ComandoDelegado(() => _ = GuardarAsync(), () => _puedeEditar && !_cargando);
        DescartarCommand = new ComandoDelegado(Descartar, () => _tieneCambios);
        GenerarCommand = new ComandoDelegado(() => _ = GenerarAsync(), () => _puedeEditar && !_cargando);
        EnviarCorreoCommand = new ComandoDelegado(() => _ = EnviarCorreoAsync(), () => _modulo.Correo is not null && !_cargando && !_original.EsNuevo);
        EnviarWhatsAppCommand = new ComandoDelegado(() => _ = EnviarWhatsAppAsync(), () => _modulo.WhatsApp is not null && !_cargando && !_original.EsNuevo);
        CertificadoEmpadronamientoCommand = new ComandoDelegado(() => _ = CertificadoEmpadronamientoAsync(), () => _puedeEditar && !_cargando && !_original.EsNuevo && !EsBaja);
        AnadirArrendatarioCommand = new ComandoDelegado(() => _ = AnadirAsync(PapelesContrato.Arrendatario), () => _puedeEditar && !_cargando);
        AnadirAvalistaCommand = new ComandoDelegado(() => _ = AnadirAsync(PapelesContrato.Avalista), () => _puedeEditar && !_cargando);
        AbrirActivoCommand = new ComandoDelegado(() => { if (_activo is not null) _modulo.AbrirActivo?.Invoke(_activo.Id, null); }, () => _activo is not null && _modulo.AbrirActivo is not null);
        VerProgramadaCommand = new ComandoDelegado(() => { if (_original.IdFacturaProgramada is int p) _modulo.AbrirProgramada(p); }, () => _original.IdFacturaProgramada is not null);
        ReleerDatosCommand = new ComandoDelegado(() => _ = RecomponerAsync(recargarDatos: true));
    }

    public int Id => _original.Id;

    // ---------- pestaña ----------

    public string Titulo => _original.Baja is { } baja ? $"Baja de {ContratoAlquiler.RotuloDe(baja.IdContratoOrigen)}" : _original.EsNuevo ? "Contrato nuevo" : $"Contrato {_original.Rotulo}";
    public string Ayuda => _tieneCambios ? $"{Titulo} · con cambios sin guardar" : Titulo;
    public string Icono => "doc";
    public bool TieneCambios => _tieneCambios;
    public bool GuardadoFallido => _guardadoFallido;
    public object Vista => _vista ??= new Vistas.VistaFichaContrato { DataContext = this };
    public IReadOnlyList<string> DescribirCambios() => _tieneCambios ? [$"{Titulo}: cambios sin guardar"] : [];

    public void Descartar()
    {
        if (_original.EsNuevo && _original.Baja is { } baja) { _ = BajaDeAsync(baja.IdContratoOrigen); return; }
        if (_original.EsNuevo && _tipo is not null) { _ = NuevoAsync(_tipo.Codigo, marcarCambios: false); return; }
        _ = CargarAsync(_original.Id);
    }

    public void AlCerrar()
    {
        _temporizador.Stop();
        _modulo.FichaContratoCerrada(this);
    }

    public bool PuedeEditar => _puedeEditar;
    public bool SoloLectura => !_puedeEditar;

    public EstadoVista Estado { get => _estado; private set => Fijar(ref _estado, value); }
    public string MensajeEstado { get => _mensajeEstado; private set => Fijar(ref _mensajeEstado, value); }
    public string TituloEstado => Estado == EstadoVista.Error ? "No he podido abrir el contrato" : "Leyendo el contrato…";

    /// <summary>0 Datos, 1 Cláusulas, 2 Faltan, 3 Documentos, 4 Tareas.</summary>
    public int Pestana
    {
        get => _pestana;
        set { if (Fijar(ref _pestana, value)) Avisar(nameof(VerDocumentoElegido), nameof(SinPanelDerecho), nameof(VerContrato)); }
    }

    /// <summary>Pide a la vista que lleve el foco al campo (por el nombre de la propiedad del contrato).</summary>
    public event Action<string>? EnfocarCampo;

    /// <summary>El documento ha cambiado: la vista repinta la vista previa.</summary>
    public event Action? DocumentoCambiado;

    // ---------- carga ----------

    private async Task PrepararAsync()
    {
        _puedeEditar = await _modulo.Servicios.Facturas.PuedeAsync(Acciones.FacturasEditar);
        _biblioteca ??= await _servicio.BibliotecaAsync();
        if (_formas.Count == 0) _formas = await _servicio.FormasPagoAsync();
        if (_terceros.Count == 0) _terceros = await _servicio.TercerosAsync();
        Tipos = TiposOfrecidos();
        FormasPago = _formas;
        Avisar(nameof(Tipos), nameof(FormasPago), nameof(PuedeEditar), nameof(SoloLectura));
        if (_biblioteca.Tipos.Count == 0)
            throw new InvalidOperationException("No hay tipos de contrato. La base de datos no tiene la biblioteca de contratos: ábrela con la versión actual del programa para que se actualice.");
    }

    internal async Task NuevoAsync(string? codigoTipo = null, bool marcarCambios = false)
    {
        try
        {
            _cargando = true;
            Estado = EstadoVista.Cargando;
            await PrepararAsync();
            var tipo = (codigoTipo is null ? null : _biblioteca!.Tipo(codigoTipo)) ?? _biblioteca!.TiposAlta.FirstOrDefault() ?? _biblioteca.Tipos[0];
            var c = await _servicio.NuevoAsync(_modulo.Servicios.Trabajo.IdSociedad, tipo);
            await Mostrar(c);
            _tieneCambios = marcarCambios;
            Avisar(nameof(TieneCambios), nameof(Ayuda));
        }
        catch (Exception ex) when (ex is ProConta.Datos.Persistencia.ExcepcionDatos or InvalidOperationException)
        {
            Fallo(ex);
        }
    }

    internal async Task CargarAsync(int id)
    {
        try
        {
            _cargando = true;
            Estado = EstadoVista.Cargando;
            await PrepararAsync();
            var c = await _servicio.CargarAsync(id);
            if (c is null)
            {
                Estado = EstadoVista.Error;
                MensajeEstado = "Este contrato ya no existe: otro operador lo ha eliminado. Cierra la pestaña.";
                return;
            }
            await Mostrar(c);
        }
        catch (Exception ex) when (ex is ProConta.Datos.Persistencia.ExcepcionDatos or InvalidOperationException)
        {
            Fallo(ex);
        }
    }

    private void Fallo(Exception ex)
    {
        Estado = EstadoVista.Error;
        Avisar(nameof(TituloEstado));
        MensajeEstado = ex is ProConta.Datos.Persistencia.ExcepcionDatos d ? d.Error.TextoOperador() : FallosFacturacion.Leer(ex, "cargar el contrato");
    }

    private async Task Mostrar(ContratoAlquiler c)
    {
        _cargando = true;
        try
        {
            _original = c;
            Tipos = TiposOfrecidos();
            await CargarBajaAsync(c);
            if (_tareas is null && !c.EsNuevo) _tareas = _modulo.TareasDeContrato?.Invoke(c.Id, c.Rotulo);
            _tipo = _biblioteca!.Tipo(c.IdTipoContrato) ?? _biblioteca.Tipos[0];
            _activos = await _servicio.ActivosAsync(c.IdSociedad, _tipo, c.IdActivo);
            _activo = _activos.FirstOrDefault(a => a.Id == c.IdActivo);
            // Se rehace al mostrar el contrato guardado: así recoge el PDF firmado recién adjuntado y un cambio de activo.
            if (!c.EsNuevo && _modulo.DocumentosDeContrato?.Invoke(c.Id, c.Rotulo, c.IdActivo, _activo?.Nombre) is { } par) (_documentosPanel, _previaDocumento) = (par.Panel, par.Previa);
            _lugar = c.LugarFirma ?? "";
            _firma = TextoFecha(c.FechaFirma);
            _inicio = TextoFecha(c.FechaInicio);
            _duracion = TextoEntero(c.DuracionAnios);
            _obligado = TextoEntero(c.MesesObligado);
            _preaviso = TextoEntero(c.DiasPreaviso);
            _noProrroga = TextoEntero(c.DiasAvisoNoProrroga);
            _renta = c.Renta is decimal r ? Formatos.Numero(r) : "";
            _forma = _formas.FirstOrDefault(f => f.Id == c.FormaDePago);
            _indice = Indices.FirstOrDefault(i => i.Valor == c.Indice) ?? Indices[2];
            _fianza = c.FianzaMensualidades.ToString(CultureInfo.InvariantCulture);
            _garantia = c.GarantiaMensualidades.ToString(CultureInfo.InvariantCulture);
            _actividad = c.Actividad ?? "";
            _ocupantes = TextoEntero(c.Ocupantes);
            _juzgado = c.Juzgado ?? "";
            _notas = c.Notas ?? "";
            _crearProgramada = c.CrearProgramada;
            foreach (var g in Gastos) g.Cargar(c.ConceptosArrendatario.Contains(g.Concepto.Codigo, StringComparer.OrdinalIgnoreCase));
            _marcadas = new Dictionary<int, bool>(c.Marcadas);

            Arrendatarios.Clear();
            Avalistas.Clear();
            foreach (var p in c.Personas)
                if (await CrearPersonaAsync(p.Papel, p.IdTercero, p.IdTerceroRepresentante) is { } vm)
                    (p.Papel == PapelesContrato.Avalista ? Avalistas : Arrendatarios).Add(vm);

            Bloques.Clear();
            var secciones = _biblioteca.Secciones(_tipo.Id);
            foreach (var b in secciones) Bloques.Add(new BloqueContratoVM(this, b));
            foreach (var p in c.Propias)
            {
                var destino = SeccionPara(p.IdBloque, secciones);
                if (destino is not null) Bloques.First(x => x.Bloque.Id == destino.Id).Propias.Add(new ClausulaPropiaVM(this, destino.Id, p.Nombre, p.Texto));
            }
            ReconstruirClausulas();

            _tieneCambios = false;
            _guardadoFallido = false;
            Estado = EstadoVista.Contenido;
            Avisar(string.Empty);
        }
        finally { _cargando = false; }
        await RecomponerAsync(recargarDatos: true);
        CommandManager.InvalidateRequerySuggested();
    }

    /// <summary>
    /// La sección de este tipo para una cláusula propia: la misma si es del tipo; si viene de otro tipo (se ha cambiado el tipo), la que se
    /// llama igual o, si no hay, la última numerada.
    /// </summary>
    private BloqueContrato? SeccionPara(int idBloque, IReadOnlyList<BloqueContrato> secciones)
    {
        if (secciones.FirstOrDefault(s => s.Id == idBloque) is { } misma) return misma;
        var origen = _biblioteca?.Bloques.FirstOrDefault(b => b.Id == idBloque);
        return (origen is null ? null : secciones.FirstOrDefault(s => s.Codigo.Equals(origen.Codigo, StringComparison.OrdinalIgnoreCase)
                   || ProConta.Facturacion.Contratos.PegadoContrato.LimpiarTitulo(s.Titulo).Equals(ProConta.Facturacion.Contratos.PegadoContrato.LimpiarTitulo(origen.Titulo), StringComparison.OrdinalIgnoreCase)))
               ?? secciones.LastOrDefault(s => !s.EsEspecial) ?? secciones.LastOrDefault();
    }

    private async Task<PersonaContratoVM?> CrearPersonaAsync(string papel, int idTercero, int? idRepresentante)
    {
        var t = _terceros.FirstOrDefault(x => x.Id == idTercero);
        if (t is null)
        {
            // Un tercero dado de baja que ya estaba en el contrato: se sigue enseñando.
            var todos = await _servicio.TercerosAsync();
            t = todos.FirstOrDefault(x => x.Id == idTercero) ?? new TerceroElegible(idTercero, $"Tercero {idTercero}", null, false, false);
        }
        IReadOnlySet<int> habituales = new HashSet<int>();
        if (t.EsEmpresa)
        {
            var relacionados = await _servicio.RepresentantesAsync(t.Id);
            habituales = relacionados.ToHashSet();
            idRepresentante ??= relacionados.FirstOrDefault() is int r and > 0 ? r : null;
        }
        return new PersonaContratoVM(this, papel, t, habituales, _terceros.FirstOrDefault(x => x.Id == idRepresentante && !x.EsEmpresa));
    }

    // ---------- campos ----------

    public IReadOnlyList<TipoContrato> Tipos { get; private set; } = [];
    public IReadOnlyList<FormaPagoContrato> FormasPago { get; private set; } = [];
    public IReadOnlyList<OpcionContrato> Indices { get; }
    public IReadOnlyList<OpcionContrato> Formatos_ { get; }
    public IReadOnlyList<GastoVM> Gastos { get; }
    public IReadOnlyList<ActivoElegible> Activos => _activos;
    public ObservableCollection<PersonaContratoVM> Arrendatarios { get; } = [];
    public ObservableCollection<PersonaContratoVM> Avalistas { get; } = [];
    public ObservableCollection<BloqueContratoVM> Bloques { get; } = [];
    public ObservableCollection<FaltaContratoVM> Faltan { get; } = [];

    /// <summary>Tipo de contrato. En un contrato nuevo, cambiarlo vuelve a poner los valores por defecto del tipo.</summary>
    public TipoContrato? Tipo
    {
        get => _tipo;
        set
        {
            if (value is null || value == _tipo || _cargando) return;
            if (_original.EsNuevo) { _ = CambiarTipoAsync(value); return; }
            if (_original.EsBaja) { _ = CambiarTipoAsync(value); return; }
            var r = _modulo.Dialogos.Preguntar("Cambiar el tipo de contrato", $"¿Paso este contrato a «{value.Nombre}»?",
                ["Se ponen los valores por defecto del tipo nuevo (duración, preavisos, forma de pago, índice, IVA, fianza y gastos) y las cláusulas opcionales vuelven a su valor por defecto.",
                 "El activo se mantiene solo si es de un tipo que admite el contrato nuevo."],
                new OpcionMensaje("Cambiar el tipo", "Pone los valores por defecto del tipo nuevo", Principal: true), new OpcionMensaje("Cancelar", "Lo deja como está", Cancelar: true));
            if (r == 0) _ = CambiarTipoAsync(value);
            else Avisar();
        }
    }

    private async Task CambiarTipoAsync(TipoContrato t)
    {
        var c = Construir();
        // Un acuerdo de baja solo cambia de plantilla: no tiene valores por defecto del tipo que poner.
        if (c.EsBaja) { c.IdTipoContrato = t.Id; c.Marcadas.Clear(); }
        else c.AplicarTipo(t, ServicioContratos.FormaPorDefecto(_formas, t.ClaseFormaPago));
        var activos = await _servicio.ActivosAsync(c.IdSociedad, t, c.EsBaja ? c.IdActivo : null);
        if (c.IdActivo is int a && activos.All(x => x.Id != a)) c.IdActivo = null;
        await Mostrar(c);
        Cambiado(datos: true);
    }

    public ActivoElegible? Activo { get => _activo; set { if (Fijar(ref _activo, value)) { Cambiado(datos: true); Avisar(nameof(Subtitulo)); } } }
    public string LugarFirma { get => _lugar; set => Editar(ref _lugar, value); }
    public string FechaFirma { get => _firma; set => Editar(ref _firma, value); }
    public string FechaInicio { get => _inicio; set { if (Editar(ref _inicio, value)) Avisar(nameof(Vencimiento), nameof(TextoProgramada), nameof(TextoPrimeraCuota)); } }
    public string Duracion { get => _duracion; set { if (Editar(ref _duracion, value)) Avisar(nameof(Vencimiento)); } }
    public string Vencimiento => Construir().FechaVencimiento is { } v ? TextosContrato.FechaLarga(v) : "—";
    public string MesesObligado { get => _obligado; set => Editar(ref _obligado, value); }
    public string DiasPreaviso { get => _preaviso; set => Editar(ref _preaviso, value); }
    public string DiasAvisoNoProrroga { get => _noProrroga; set => Editar(ref _noProrroga, value); }
    public string Renta { get => _renta; set { if (Editar(ref _renta, value)) Avisar(nameof(TextoFianza), nameof(TextoProgramada), nameof(TextoPrimeraCuota)); } }
    public FormaPagoContrato? FormaPago { get => _forma; set { if (Fijar(ref _forma, value)) { Cambiado(datos: true); Avisar(nameof(TextoProgramada)); } } }
    public OpcionContrato Indice { get => _indice; set { if (value is not null && Fijar(ref _indice, value)) { Cambiado(); Avisar(nameof(TextoProgramada)); } } }
    /// <summary>Primera cuota (sin IVA): la renta entera si empieza el día 1; si no, prorrateada por los días que quedan del mes de inicio.</summary>
    public string TextoPrimeraCuota
    {
        get
        {
            var c = Construir();
            if (c.PrimeraCuota is not decimal p) return "—";
            return c.PrimeraCuotaProrrateada
                ? $"{Formatos.Importe(p)} ({c.DiasPrimeraCuota} de {DateTime.DaysInMonth(c.FechaInicio!.Value.Year, c.FechaInicio.Value.Month)} días)"
                : $"{Formatos.Importe(p)} (mes completo)";
        }
    }

    public string TextoIva => _tipo is null ? "" : _tipo.ConIva
        ? $"IVA {TextosContrato.Porcentaje(_original.PorcentajeIva)} % · retención {TextosContrato.Porcentaje(_original.PorcentajeRetencion)} %"
        : "Exenta de IVA";
    public string Fianza { get => _fianza; set { if (Editar(ref _fianza, value)) Avisar(nameof(TextoFianza)); } }
    public string Garantia { get => _garantia; set { if (Editar(ref _garantia, value)) Avisar(nameof(TextoFianza)); } }
    public string TextoFianza
    {
        get
        {
            var c = Construir();
            return c.Renta is null ? "—" : $"{Formatos.Importe(c.Fianza + c.Garantia)} ({Formatos.Importe(c.Fianza)} de fianza" + (c.Garantia > 0 ? $" + {Formatos.Importe(c.Garantia)} de garantía)" : ")");
        }
    }
    public string Actividad { get => _actividad; set => Editar(ref _actividad, value); }
    public string Ocupantes { get => _ocupantes; set => Editar(ref _ocupantes, value); }
    public string Juzgado { get => _juzgado; set => Editar(ref _juzgado, value); }
    public string Notas { get => _notas; set => Editar(ref _notas, value, componer: false); }
    public bool CrearProgramada { get => _crearProgramada; set { if (Fijar(ref _crearProgramada, value)) Cambiado(componer: false); } }
    public bool TieneProgramada => _original.IdFacturaProgramada is not null;
    public bool PuedeCrearProgramada => _original.IdFacturaProgramada is null;
    public string TextoProgramada
    {
        get
        {
            if (_original.IdFacturaProgramada is int p) return $"Este contrato ya tiene su factura programada ({Programadas.FacturaProgramada.RotuloDe(p)}); no se crea otra.";
            var c = Construir();
            var r = c.Renta ?? 0m;
            var total = c.ConIva ? r + Math.Round(r * c.PorcentajeIva / 100m, 2) - Math.Round(r * c.PorcentajeRetencion / 100m, 2) : r;
            var primera = c.PrimeraCuotaProrrateada && c.PrimeraCuota is decimal pc
                ? $"Primera factura en borrador con la primera cuota de {Formatos.Importe(pc)} (del {Formatos.Fecha(c.FechaInicio!.Value)} al {Formatos.Fecha(c.FinPrimeraCuota!.Value)}); después, mensual, día 1, desde el {Formatos.Fecha(c.FinPrimeraCuota.Value.AddDays(1))}"
                : $"Primera factura en borrador; mensual, día 1, desde {(c.FechaInicio is { } i ? Formatos.Fecha(i) : "—")}";
            return $"{primera} · {Formatos.Importe(r)}" + (c.ConIva ? $" + IVA − retención = {Formatos.Importe(total)}" : "") +
                   $" · {_forma?.Descripcion ?? "sin forma de pago"} · " + (string.IsNullOrEmpty(c.Indice) ? "sin revisión" : $"revisión {c.Indice} desde {(c.FechaPrimeraRevision is { } f ? Formatos.Fecha(f) : "—")}");
        }
    }

    public OpcionContrato Formato { get => _formato; set { if (value is not null) Fijar(ref _formato, value); } }
    public bool Resaltar { get => _resaltar; set { if (Fijar(ref _resaltar, value)) DocumentoCambiado?.Invoke(); } }

    public string Subtitulo
    {
        get
        {
            var p = Arrendatarios.FirstOrDefault();
            var quien = p is null ? "Sin arrendatario" : p.Nombre + (Arrendatarios.Count > 1 ? $" y {Arrendatarios.Count - 1} más" : "");
            return $"{quien} · {_activo?.Rotulo ?? "sin activo"}";
        }
    }
    public string TextoEstadoContrato => _original.EstaDeBaja ? $"De baja desde el {Formatos.Fecha(_original.FechaBaja ?? default)}"
        : BajaConfirmada ? "Baja confirmada"
        : _original.EsNuevo ? "Nuevo" : _original.Estado == EstadosContrato.Firmado ? "Firmado"
        : _original.Estado == EstadosContrato.Generado ? (EsBaja ? "Generado, sin confirmar" : "Generado") : "Borrador";
    public string? TextoGenerado => _original.FechaGeneracion is { } g ? $"Último documento: {Formatos.Fecha(g)} por {_original.OperadorGeneracion}" + (_original.GeneradoComoBorrador ? " (como BORRADOR)" : "") : null;

    public ICommand GuardarCommand { get; }
    public ICommand DescartarCommand { get; }
    public ICommand GenerarCommand { get; }
    public ICommand EnviarCorreoCommand { get; }
    /// <summary>«Enviar por WhatsApp…» del contrato en PDF al arrendatario (integraciones/whatsapp E4); solo con WhatsApp activo.</summary>
    public ICommand EnviarWhatsAppCommand { get; }
    public bool WhatsAppActivo => _modulo.WhatsApp is not null;
    /// <summary>«Certificado de empadronamiento…» (facturacion/contratos/certificado-empadronamiento): generarlo y abrirlo, o mandarlo por correo o WhatsApp.</summary>
    public ICommand CertificadoEmpadronamientoCommand { get; }
    public ICommand AnadirArrendatarioCommand { get; }
    public ICommand AnadirAvalistaCommand { get; }
    public ICommand AbrirActivoCommand { get; }
    public ICommand VerProgramadaCommand { get; }
    public ICommand ReleerDatosCommand { get; }

    // ---------- documento ----------

    public DocumentoContrato? Documento => _documento;
    public string ResumenDocumento => _documento?.Resumen ?? "";
    public int NumeroFaltan => _documento?.Faltan.Count ?? 0;
    public bool HayFaltan => NumeroFaltan > 0;
    private System.Windows.FrameworkElement? _tareas;

    /// <summary>Apartado Tareas del contrato (tareas 2026-12-15); null mientras no esté guardado.</summary>
    public System.Windows.FrameworkElement? PanelTareas => _tareas;
    public bool HayTareas => _tareas is not null;

    private System.Windows.FrameworkElement? _documentosPanel;
    private System.Windows.FrameworkElement? _previaDocumento;
    public const int PestanaDocumentos = 3, PestanaTareas = 4;

    /// <summary>Vista previa del documento elegido en la pestaña Documentos; ocupa el panel derecho en lugar del texto del contrato.</summary>
    public System.Windows.FrameworkElement? PreviaDocumento => _previaDocumento;
    public bool VerDocumentoElegido => _pestana == PestanaDocumentos && _previaDocumento is not null;
    /// <summary>En Tareas no hay panel derecho: la lista ocupa todo el ancho.</summary>
    public bool SinPanelDerecho => _pestana == PestanaTareas;
    public bool VerContrato => !VerDocumentoElegido && !SinPanelDerecho;

    /// <summary>Apartado Documentos del contrato y de su activo (generar-contratos-a-partir-de-pdf 2026-12-28); null mientras no esté guardado.</summary>
    public System.Windows.FrameworkElement? PanelDocumentos => _documentosPanel;
    public bool HayDocumentos => _documentosPanel is not null;

    public string TextoPestanaFaltan => NumeroFaltan > 0 ? $"Faltan ({NumeroFaltan})" : "Faltan";
    public string InfoPie => NumeroFaltan > 0
        ? $"Faltan {Formatos.Plural(NumeroFaltan, "dato", "datos")}: el documento se puede generar como borrador (con la marca «BORRADOR»), pero no darse por definitivo."
        : EsBaja ? "Todo completo. Genera el acuerdo, envíalo a firmar y confirma la baja cuando esté firmado."
        : _original.Estado == EstadosContrato.Firmado ? "Contrato firmado: su documento es el PDF firmado adjunto, que está en Documentos."
        : "Todo completo. Al generar, el documento queda en el gestor documental y el contrato guarda el texto exacto que se generó.";

    private bool _pendienteDatos;
    private int _composiciones;

    /// <summary>Un campo ha cambiado: hay cambios y, si afecta al documento, se recompone (con los datos de fuera si es el activo o una persona).</summary>
    internal void Cambiado(bool componer = true, bool datos = false)
    {
        if (_cargando) return;
        if (!_tieneCambios) { _tieneCambios = true; Avisar(nameof(TieneCambios), nameof(Ayuda)); }
        CommandManager.InvalidateRequerySuggested();
        if (!componer) return;
        _pendienteDatos |= datos;
        _temporizador.Stop();
        _temporizador.Start();
    }

    private bool Editar(ref string campo, string? valor, bool componer = true, [System.Runtime.CompilerServices.CallerMemberName] string? propiedad = null)
    {
        if (!Fijar(ref campo, valor ?? "", propiedad)) return false;
        Cambiado(componer);
        return true;
    }

    private Dictionary<int, bool> _marcadas = [];

    private async Task RecomponerAsync(bool recargarDatos)
    {
        if (_biblioteca is null || _tipo is null) return;
        var n = ++_composiciones;
        _pendienteDatos = false;
        var c = Construir();
        try
        {
            if (recargarDatos || _datos is null || _datos.Tipo.Id != _tipo.Id)
                _datos = await _servicio.DatosAsync(c, _tipo, _modulo.Servicios.Trabajo.IdSociedadEjercicio);
            if (n != _composiciones) return;
            _documento = ComposicionContrato.Componer(c, _biblioteca, _datos);
        }
        catch (ProConta.Datos.Persistencia.ExcepcionDatos ex)
        {
            _modulo.Avisar("No he podido leer los datos del contrato: " + ex.Error.Mensaje);
            return;
        }
        ReconstruirClausulas();
        Faltan.Clear();
        foreach (var f in _documento.Faltan) Faltan.Add(new FaltaContratoVM(f, new ComandoDelegado(() => IrAFalta(f))));
        Avisar(nameof(Documento), nameof(ResumenDocumento), nameof(NumeroFaltan), nameof(HayFaltan), nameof(TextoPestanaFaltan), nameof(InfoPie), nameof(Subtitulo), nameof(TextoIva), nameof(TextoFianza),
            nameof(TextoProgramada), nameof(TextoPrimeraCuota), nameof(TextoEstadoContrato), nameof(TextoGenerado), nameof(Titulo), nameof(TieneProgramada), nameof(PuedeCrearProgramada));
        AvisarBaja();
        DocumentoCambiado?.Invoke();
    }

    /// <summary>Rehace la lista de cláusulas de cada bloque (las del tipo, con su estado; una de avalista por avalista).</summary>
    private void ReconstruirClausulas()
    {
        if (_biblioteca is null || _tipo is null) return;
        var c = Construir();
        foreach (var b in Bloques)
        {
            var existentes = b.Clausulas.ToList();
            var deseadas = new List<ClausulaContratoVM>();
            foreach (var cl in _biblioteca.De(b.Bloque.Id))
            {
                // Las que se repiten por persona salen una vez por cada firmante o avalista, con su nombre.
                if (cl.RepiteCada is { } cada)
                {
                    var personas = cada == CamposContrato.Avalista ? Avalistas : Arrendatarios;
                    var sale = ComposicionContrato.Sale(cl, c, _tipo, _datos?.ClaseFormaPago ?? _forma?.Clase);
                    foreach (var pe in personas)
                    {
                        var rotulo = $"{cl.Nombre}: {pe.Nombre}";
                        var vm = existentes.FirstOrDefault(e => e.Clausula == cl && e.Nombre == rotulo) ?? new ClausulaContratoVM(this, cl, rotulo);
                        vm.Fijar(c.EstaMarcada(cl), sale);
                        deseadas.Add(vm);
                    }
                    if (personas.Count == 0)
                    {
                        var rotulo = $"{cl.Nombre} (sin {(cada == CamposContrato.Avalista ? "avalistas" : "firmantes")}: no sale)";
                        var vm = existentes.FirstOrDefault(e => e.Clausula == cl && e.Nombre == rotulo) ?? new ClausulaContratoVM(this, cl, rotulo);
                        vm.Fijar(c.EstaMarcada(cl), false);
                        deseadas.Add(vm);
                    }
                    continue;
                }
                var v = existentes.FirstOrDefault(e => e.Clausula == cl) ?? new ClausulaContratoVM(this, cl);
                v.Fijar(c.EstaMarcada(cl), ComposicionContrato.Sale(cl, c, _tipo, _datos?.ClaseFormaPago ?? _forma?.Clase));
                deseadas.Add(v);
            }
            if (!deseadas.SequenceEqual(existentes))
            {
                b.Clausulas.Clear();
                foreach (var d in deseadas) b.Clausulas.Add(d);
            }
        }
    }

    // ---------- construir el contrato desde la pantalla ----------

    internal ContratoAlquiler Construir()
    {
        var c = _original.Clonar();
        if (_tipo is not null && c.IdTipoContrato == 0) c.IdTipoContrato = _tipo.Id;
        if (_tipo is not null) c.IdTipoContrato = _tipo.Id;
        c.IdActivo = _activo?.Id;
        c.LugarFirma = Vacio(_lugar);
        c.FechaFirma = Fecha(_firma);
        c.FechaInicio = Fecha(_inicio);
        c.DuracionAnios = Entero(_duracion);
        c.MesesObligado = Entero(_obligado);
        c.DiasPreaviso = Entero(_preaviso);
        c.DiasAvisoNoProrroga = Entero(_noProrroga);
        c.Renta = Formatos.LeerImporte(_renta, out var r) && _renta.Trim().Length > 0 ? r : null;
        c.FormaDePago = _forma?.Id;
        c.Indice = _indice.Valor;
        c.FianzaMensualidades = Entero(_fianza) ?? 0;
        c.GarantiaMensualidades = Entero(_garantia) ?? 0;
        c.Actividad = Vacio(_actividad);
        c.Ocupantes = Entero(_ocupantes);
        c.Juzgado = Vacio(_juzgado);
        c.Notas = Vacio(_notas);
        c.CrearProgramada = _crearProgramada;
        c.ConceptosArrendatario = Gastos.Where(g => g.Marcado).Select(g => g.Concepto.Codigo).ToList();
        c.Personas = [.. Arrendatarios.Select(p => p.Modelo), .. Avalistas.Select(p => p.Modelo)];
        foreach (var b in Bloques)
            foreach (var cl in b.Clausulas.Where(x => x.EsOpcional))
                _marcadas[cl.Clausula.Id] = cl.Marcada;
        c.Marcadas = _marcadas.Where(m => _biblioteca?.Clausulas.FirstOrDefault(x => x.Id == m.Key) is { EsOpcional: true } cl && cl.MarcadaPorDefecto != m.Value)
            .ToDictionary(m => m.Key, m => m.Value);
        c.Propias = Bloques.SelectMany(b => b.Propias.Select(p => new ClausulaPropia(b.Bloque.Id, p.Nombre.Trim(), p.Texto))).ToList();
        c.Baja = ConstruirBaja();
        return c;
    }

    /// <summary>Lo escrito que no se puede leer (fechas, números), con el mensaje para el operador.</summary>
    private List<Error> ErroresDeFormato()
    {
        var e = new List<Error>();
        void Revisar(string texto, bool valido, string campo, string accion)
        {
            if (texto.Trim().Length > 0 && !valido) e.Add(new Error("Contratos.Formato", $"No entiendo «{texto.Trim()}» en «{campo}».", _original.Rotulo, null, accion));
        }
        Revisar(_firma, Fecha(_firma) is not null, "Fecha de firma", "Escribe la fecha como día/mes/año (por ejemplo 1/3/2027).");
        Revisar(_inicio, Fecha(_inicio) is not null, "Fecha de inicio", "Escribe la fecha como día/mes/año (por ejemplo 1/3/2027).");
        foreach (var (t, n) in new[] { (_duracion, "Duración (años)"), (_obligado, "Obligado cumplimiento (meses)"), (_preaviso, "Preaviso de renuncia (días)"), (_noProrroga, "Aviso de no prórroga (días)"),
                     (_fianza, "Fianza legal (mensualidades)"), (_garantia, "Garantía adicional (mensualidades)"), (_ocupantes, "Número máximo de ocupantes") })
            Revisar(t, Entero(t) is not null, n, "Escribe un número entero.");
        Revisar(_renta, Formatos.LeerImporte(_renta, out _), "Renta mensual", "Escribe un importe, por ejemplo 780,00.");
        ErroresDeFormatoBaja(Revisar);
        return e;
    }

    // ---------- personas y cláusulas propias ----------

    private async Task AnadirAsync(string papel)
    {
        var avalista = papel == PapelesContrato.Avalista;
        // Un avalista es una persona física que firma como fiador solidario: las empresas no salen.
        var t = Buscar(avalista ? "Añadir un avalista" : "Añadir un arrendatario",
            avalista ? "Una persona física, que firma como fiador solidario. No necesita el rol de cliente." : "Firma el contrato como parte arrendataria. Para la factura programada necesita el rol de cliente.",
            x => !EnElContrato(x.IdTercero) && (!avalista || x.Tipo != TipoPersona.Juridica), null, ("tercero", "terceros"));
        if (t is null || await CrearPersonaAsync(papel, t.Id, null) is not { } vm) return;
        (avalista ? Avalistas : Arrendatarios).Add(vm);
        Avisar(nameof(Subtitulo));
        Cambiado(datos: true);
    }

    private bool EnElContrato(int idTercero) => Arrendatarios.Concat(Avalistas).Any(p => p.Tercero.Id == idTercero);

    /// <summary>Persona física que firma por una empresa; salen primero sus administradores y representantes.</summary>
    internal TerceroElegible? BuscarPersona(string titulo, IReadOnlySet<int> primero) =>
        Buscar(titulo, primero.Count > 0 ? "Salen primero los administradores y representantes de la empresa." : null, t => t.Tipo != TipoPersona.Juridica, primero, ("persona", "personas"));

    /// <summary>Empresa por la que firma la persona (las que aún no están en el contrato).</summary>
    internal TerceroElegible? BuscarEmpresa(string persona) =>
        Buscar("Empresa representada", $"La arrendataria pasa a ser la empresa, representada por {persona}.", t => t.Tipo == TipoPersona.Juridica && !EnElContrato(t.IdTercero), null, ("empresa", "empresas"));

    /// <summary>Ventana común «Buscar tercero»; lo elegido se añade a los terceros de la ficha si se ha dado de alta con ella abierta.</summary>
    private TerceroElegible? Buscar(string titulo, string? explicacion, Func<TerceroEncontrado, bool> admite, IReadOnlySet<int>? primero, (string, string) nombre)
    {
        var e = _modulo.Dialogos.ElegirTercero(new PeticionTercero(titulo) { Explicacion = explicacion, Admite = admite, Primero = primero, Nombre = nombre });
        if (e is null) return null;
        var t = new TerceroElegible(e.IdTercero, e.Nombre.Trim(), e.Nif?.Trim(), e.Tipo == TipoPersona.Juridica, e.Roles.Any(r => r.Rol == RolBusqueda.Cliente));
        _terceros = [.. _terceros.Where(x => x.Id != t.Id), t];
        return t;
    }

    /// <summary>Partiendo de la persona: la sustituye por la empresa que representa, con ella como representante.</summary>
    internal async void RepresentarA(PersonaContratoVM persona, TerceroElegible empresa)
    {
        if (!_puedeEditar) return;
        var i = Arrendatarios.IndexOf(persona);
        if (i < 0) return;
        var vm = await CrearPersonaAsync(PapelesContrato.Arrendatario, empresa.Id, persona.Tercero.Id);
        if (vm is null) return;
        Arrendatarios[i] = vm;
        Avisar(nameof(Subtitulo));
        Cambiado(datos: true);
        _modulo.Avisar($"{persona.Nombre} firma ahora en representación de {empresa.Nombre}, que es la arrendataria.");
    }

    internal void Quitar(PersonaContratoVM p)
    {
        Arrendatarios.Remove(p);
        Avalistas.Remove(p);
        Avisar(nameof(Subtitulo));
        Cambiado(datos: true);
    }


    internal void QuitarPropia(ClausulaPropiaVM p)
    {
        foreach (var b in Bloques) b.Propias.Remove(p);
        Cambiado();
    }

    internal void AbrirTercero(int id) => _modulo.AbrirFichaTercero(id);

    /// <summary>Lleva a completar un dato que falta: el campo del contrato, la ficha del activo, la del tercero o los datos de la sociedad.</summary>
    public void IrAFalta(DatoQueFalta? f)
    {
        if (f is null) return;
        switch (f.Origen)
        {
            case OrigenDato.Activo when f.IdEntidad is int a && _modulo.AbrirActivo is not null:
                // Abre la ficha en Datos con el cursor en el campo que falta (dirección del activo 2026-12-10 18:35).
                _modulo.AbrirActivo(a, f.Campo);
                _modulo.Avisar($"Completa «{f.Etiqueta}» en la ficha del activo y guárdala; después pulsa «Volver a leer los datos» en la pestaña Faltan.");
                break;
            case OrigenDato.Tercero when f.IdEntidad is int t:
                _modulo.AbrirFichaTercero(t);
                _modulo.Avisar($"Completa «{f.Etiqueta}» en la ficha del tercero y guárdala; después pulsa «Volver a leer los datos» en la pestaña Faltan.");
                break;
            case OrigenDato.Sociedad when f.Campo == "Administrador":
                _modulo.Dialogos.Preguntar("Firmante de la sociedad", "La sociedad no tiene ningún empleado marcado como administrador.",
                    ["El contrato lo firma por la sociedad su administrador.", "Márcalo en la ficha de su tercero: Roles › Empleado › «Administrador de la sociedad». Después pulsa «Volver a leer los datos»."],
                    AvisoErrores.Entendido);
                break;
            case OrigenDato.Sociedad when f.Campo == "Email":
                _modulo.AbrirParametros?.Invoke("cuentacorreo");
                _modulo.Avisar("El correo de la sociedad es el de su cuenta de correo del ejercicio. Complétala y pulsa «Volver a leer los datos».");
                break;
            case OrigenDato.Sociedad:
                _modulo.AbrirParametros?.Invoke("sociedades");
                _modulo.Avisar($"Completa «{f.Etiqueta}» en los datos de la empresa y pulsa «Volver a leer los datos».");
                break;
            default:
                Pestana = 0;
                EnfocarCampo?.Invoke(f.Campo);
                break;
        }
    }

    // ---------- guardar, generar y enviar ----------

    public async Task<bool> GuardarAsync()
    {
        if (!_puedeEditar) return false;
        var formato = ErroresDeFormato();
        if (formato.Count > 0)
        {
            _modulo.Dialogos.MostrarErrores("No puedo guardar el contrato", formato);
            Fallido(true);
            return false;
        }
        var era = _original.EsNuevo;
        var r = await _servicio.GuardarAsync(Construir(), _modulo.Servicios.Actor, _modulo.Servicios.Trabajo);
        if (!r.EsCorrecto)
        {
            _modulo.Dialogos.MostrarErrores("No he guardado el contrato", r.Errores);
            Fallido(true);
            return false;
        }
        Fallido(false);
        await Mostrar(r.Valor.Contrato);
        _modulo.ContratoGuardado(this, era);
        if (r.Valor.AvisoProgramada is { } aviso)
        {
            if (aviso.StartsWith("He creado la factura programada", StringComparison.Ordinal) && !aviso.Contains("pausada", StringComparison.Ordinal)) _modulo.Avisar("Contrato guardado. " + aviso);
            else _modulo.Dialogos.Preguntar("Contrato guardado", "El contrato está guardado.", [aviso], AvisoErrores.Entendido);
            _modulo.ProgramadaCambiada(_original.IdFacturaProgramada);
        }
        else _modulo.Avisar(EsBaja ? $"Acuerdo de baja {_original.Rotulo} guardado. El contrato sigue vigente hasta que confirmes la baja." : $"Contrato {_original.Rotulo} guardado.");
        return true;
    }

    private void Fallido(bool f)
    {
        if (_guardadoFallido == f) return;
        _guardadoFallido = f;
        Avisar(nameof(GuardadoFallido));
    }

    private async Task GenerarAsync()
    {
        if ((_tieneCambios || _original.EsNuevo) && !await GuardarAsync()) return;
        var formato = Enum.Parse<FormatoContrato>(_formato.Valor);
        var r = await _servicio.GenerarAsync(_original.Id, formato, _modulo.Servicios.Actor, _modulo.Servicios.Trabajo);
        if (!r.EsCorrecto)
        {
            _modulo.Dialogos.MostrarErrores("No he podido generar el contrato", r.Errores);
            return;
        }
        foreach (var ruta in r.Valor.Rutas) _modulo.Dialogos.AbrirArchivo(ruta);
        _modulo.Avisar(r.Valor.Borrador
            ? $"Documento generado como BORRADOR porque faltan {Formatos.Plural(r.Valor.Faltan, "dato", "datos")}; está guardado en Documentos."
            : EsBaja ? "Acuerdo de baja generado y guardado en Documentos, vinculado al contrato, a los arrendatarios y al activo. Cuando esté firmado, confirma la baja."
            : "Contrato generado y guardado en Documentos, vinculado al contrato, a los arrendatarios y al activo.");
        if (await _servicio.CargarAsync(_original.Id) is { } c) await Mostrar(c);
        _modulo.ContratoGuardado(this, false);
    }

    private async Task EnviarCorreoAsync()
    {
        if (_modulo.Correo is null) return;
        if (_tieneCambios && !await GuardarAsync()) return;
        var ficheros = await _servicio.FicherosGeneradosAsync(_original, _modulo.Servicios.Actor.Nombre);
        if (ficheros.Count == 0)
        {
            var o = _modulo.Dialogos.Preguntar("Enviar el contrato por correo", "Este contrato aún no tiene documento generado.",
                ["Lo genero ahora en el formato elegido abajo y lo adjunto al correo."],
                new OpcionMensaje("Generar y enviar", "Genera el documento y abre el correo", Principal: true), new OpcionMensaje("Cancelar", "No hace nada", Cancelar: true));
            if (o != 0) return;
            var g = await _servicio.GenerarAsync(_original.Id, Enum.Parse<FormatoContrato>(_formato.Valor), _modulo.Servicios.Actor, _modulo.Servicios.Trabajo);
            if (!g.EsCorrecto) { _modulo.Dialogos.MostrarErrores("No he podido generar el contrato", g.Errores); return; }
            ficheros = g.Valor.Rutas;
            if (await _servicio.CargarAsync(_original.Id) is { } c) await Mostrar(c);
        }
        var correos = await _servicio.CorreosArrendatariosAsync(_original);
        var titulo = _tipo?.Titulo ?? "Contrato de arrendamiento";
        var mensaje = new ProConta.Correo.MensajeNuevo
        {
            IdSociedadEjercicio = _modulo.Servicios.Trabajo.IdSociedadEjercicio,
            TipoOrigen = "Contrato",
            IdOrigen = _original.Id,
            ReferenciaOrigen = _original.Rotulo,
            Destinatarios = correos.Select(e => new ProConta.Correo.Destinatario(ProConta.Correo.TipoDestinatario.Para, e)).ToList(),
            Asunto = $"{titulo} · {_activo?.Nombre}".TrimEnd(' ', '·'),
            CuerpoTexto = $"Buenos días:\n\nOs adjuntamos el {titulo.ToLower(CultureInfo.GetCultureInfo("es-ES"))} para su revisión y firma.{(EsBaja ? " Devolvednos una copia firmada, por favor." : "")}\n\nUn saludo,\n{_modulo.Servicios.RazonSocial}",
            Adjuntos = ficheros.Select(f => ProConta.Correo.AdjuntoNuevo.DesdeFichero(f)).ToList(),
        };
        var aviso = correos.Count == 0 ? "Los arrendatarios no tienen email en su ficha: escribe el destinatario a mano o añádelo en la ficha del tercero." : null;
        try { await _modulo.Correo.ComponerAsync(mensaje, aviso); }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            _modulo.Dialogos.MostrarErrores("No he podido preparar el correo", [ModuloFacturacion.ErrorEnvioCorreo(ex, $"No he podido preparar el correo del contrato {_original.Rotulo}.")]);
        }
    }

    /// <summary>
    /// Manda el contrato en PDF por WhatsApp a un arrendatario (integraciones/whatsapp E4). Usa el último PDF generado; si no hay, lo genera en
    /// PDF (WhatsApp no sirve para el Word, que es para retocarlo antes de firmar).
    /// </summary>
    private async Task EnviarWhatsAppAsync()
    {
        if (_modulo.WhatsApp is null) return;
        if (_tieneCambios && !await GuardarAsync()) return;
        try
        {
            var pdf = (await _servicio.FicherosGeneradosAsync(_original, _modulo.Servicios.Actor.Nombre))
                .FirstOrDefault(f => f.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase));
            if (pdf is null)
            {
                var o = _modulo.Dialogos.Preguntar("Enviar el contrato por WhatsApp", "Este contrato aún no tiene el documento en PDF.",
                    ["Lo genero ahora en PDF, lo guardo en Documentos y lo mando."],
                    new OpcionMensaje("Generar y enviar", "Genera el contrato en PDF y abre el envío por WhatsApp", Principal: true), new OpcionMensaje("Cancelar", "No hace nada", Cancelar: true));
                if (o != 0) return;
                var g = await _servicio.GenerarAsync(_original.Id, FormatoContrato.Pdf, _modulo.Servicios.Actor, _modulo.Servicios.Trabajo);
                if (!g.EsCorrecto) { _modulo.Dialogos.MostrarErrores("No he podido generar el contrato", g.Errores); return; }
                pdf = g.Valor.Rutas.FirstOrDefault(r => r.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase));
                if (await _servicio.CargarAsync(_original.Id) is { } c) await Mostrar(c);
                if (pdf is null) return;
            }
            var titulo = _tipo?.Titulo ?? "Contrato de arrendamiento";
            await EnviarPorWhatsAppAsync(pdf, System.IO.Path.GetFileName(pdf), $"el contrato {_original.Rotulo}", "Contrato", _original.Id, titulo);
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            _modulo.Dialogos.MostrarErrores("No he podido enviar el contrato por WhatsApp", [ProConta.Datos.Persistencia.ErrorDeExcepcion.Explicar(ex, "WhatsApp.EnvioFallido",
                $"No he podido preparar el contrato {_original.Rotulo} para WhatsApp.", "No he podido leer el PDF del contrato.", "Cierra el PDF si lo tienes abierto y vuelve a probar.")]);
        }
    }

    /// <summary>Elige el arrendatario (si hay varios) y abre el envío por WhatsApp del PDF.</summary>
    private async Task EnviarPorWhatsAppAsync(string ruta, string nombreFichero, string descripcion, string tipoOrigen, int idOrigen, string documento, int? idDocumento = null)
    {
        var arrendatarios = await _servicio.ArrendatariosAsync(_original);
        if (arrendatarios.Count == 0)
        {
            _modulo.Dialogos.MostrarErrores("Enviar por WhatsApp", [new ProConta.Nucleo.Resultados.Error("WhatsApp.SinArrendatarios", $"{_original.Rotulo} no tiene arrendatarios.", _original.Rotulo,
                null, "Añade los arrendatarios en la ficha del contrato y guarda.")]);
            return;
        }
        var destino = arrendatarios[0];
        if (arrendatarios.Count > 1)
        {
            var elegibles = arrendatarios.Take(3).ToList();
            var o = _modulo.Dialogos.Preguntar("Enviar por WhatsApp", $"¿A qué arrendatario mando {descripcion}?",
                ["Se manda al móvil con la casilla WhatsApp de su ficha. Para mandarlo a los dos, vuelve a pulsar «Enviar por WhatsApp…» y elige el otro."],
                [.. elegibles.Select((a, i) => new OpcionMensaje(a.Nombre, $"Lo manda a {a.Nombre}", Principal: i == 0)), new OpcionMensaje("Cancelar", "No hace nada", Cancelar: true)]);
            if (o < 0 || o >= elegibles.Count) return;
            destino = elegibles[o];
        }
        var inmueble = _activo?.Nombre ?? "";
        await _modulo.WhatsApp!.EnviarDocumentoAsync(new ProConta.UI.Base.Envios.DocumentoEnvio(destino.IdTercero, destino.Nombre, ruta, nombreFichero, descripcion, tipoOrigen, idOrigen)
        {
            IdDocumento = idDocumento,
            Sugerencias = new Dictionary<string, string>
            {
                ["nombre"] = destino.Nombre, ["cliente"] = destino.Nombre, ["documento"] = documento, ["contrato"] = _original.Rotulo, ["inmueble"] = inmueble,
                ["vivienda"] = inmueble, ["empresa"] = _modulo.Servicios.RazonSocial,
            },
        });
    }

    /// <summary>
    /// «Certificado de empadronamiento…»: lo genera (PDF en Documentos, vinculado al contrato, a los arrendatarios y al activo) y lo abre, o lo
    /// manda por correo o por WhatsApp a los arrendatarios.
    /// </summary>
    internal async Task CertificadoEmpadronamientoAsync()
    {
        if ((_tieneCambios || _original.EsNuevo) && !await GuardarAsync()) return;
        var opciones = new List<OpcionMensaje> { new("Generar y abrir", "Genera el certificado con la fecha de hoy, lo guarda en Documentos y lo abre", Principal: true) };
        if (_modulo.Correo is not null) opciones.Add(new("Enviar por correo", "Lo genera y abre el correo con el PDF para los emails de los arrendatarios"));
        if (_modulo.WhatsApp is not null) opciones.Add(new("Enviar por WhatsApp", "Lo genera y lo manda al móvil con la casilla WhatsApp del arrendatario"));
        opciones.Add(new("Cancelar", "No hace nada", Cancelar: true));
        var o = _modulo.Dialogos.Preguntar("Certificado de empadronamiento", $"Certificado de alquiler para que los arrendatarios de {_original.Rotulo} se empadronen en la vivienda.",
            ["Lleva los datos de la empresa y de quien firma por ella, del inmueble, de los arrendatarios y las fechas del contrato. Se guarda en Documentos; cada vez que se genera queda una versión nueva con la fecha del día."],
            [.. opciones]);
        if (o < 0 || o >= opciones.Count || opciones[o].Cancelar) return;
        var r = await _servicio.GenerarCertificadoEmpadronamientoAsync(_original.Id, _modulo.Servicios.Actor, _modulo.Servicios.Trabajo);
        if (!r.EsCorrecto) { _modulo.Dialogos.MostrarErrores("No he podido generar el certificado de empadronamiento", r.Errores); return; }
        var cert = r.Valor;
        switch (opciones[o].Texto)
        {
            case "Enviar por correo":
                var correos = await _servicio.CorreosArrendatariosAsync(_original);
                var mensaje = new ProConta.Correo.MensajeNuevo
                {
                    IdSociedadEjercicio = _modulo.Servicios.Trabajo.IdSociedadEjercicio,
                    TipoOrigen = "CertificadoEmpadronamiento",
                    IdOrigen = _original.Id,
                    ReferenciaOrigen = _original.Rotulo,
                    Destinatarios = correos.Select(e => new ProConta.Correo.Destinatario(ProConta.Correo.TipoDestinatario.Para, e)).ToList(),
                    Asunto = $"Certificado de empadronamiento · {_activo?.Nombre}".TrimEnd(' ', '·'),
                    CuerpoTexto = $"Buenos días:\n\nOs adjuntamos el certificado de alquiler para el empadronamiento en la vivienda. Lo podéis presentar en el ayuntamiento junto con vuestra documentación.\n\nUn saludo,\n{_modulo.Servicios.RazonSocial}",
                    Adjuntos = [ProConta.Correo.AdjuntoNuevo.DesdeFichero(cert.Ruta)],
                };
                await _modulo.Correo!.ComponerAsync(mensaje, correos.Count == 0 ? "Los arrendatarios no tienen email en su ficha: escribe el destinatario a mano o añádelo en la ficha del tercero." : null);
                break;
            case "Enviar por WhatsApp":
                await EnviarPorWhatsAppAsync(cert.Ruta, cert.NombreFichero, "el certificado de empadronamiento", "CertificadoEmpadronamiento", _original.Id,
                    "Certificado de empadronamiento", cert.IdDocumento);
                break;
            default:
                _modulo.Dialogos.AbrirArchivo(cert.Ruta);
                _modulo.Avisar("Certificado de empadronamiento generado y guardado en Documentos, vinculado al contrato, a los arrendatarios y al activo.");
                break;
        }
    }

    // ---------- utilidades ----------

    private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-ES");
    private static string TextoFecha(DateTime? f) => f is { } d ? d.ToString("dd/MM/yyyy", Es) : "";
    private static string TextoEntero(int? n) => n?.ToString(CultureInfo.InvariantCulture) ?? "";
    private static string? Vacio(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
    private static int? Entero(string? t) => int.TryParse((t ?? "").Trim(), NumberStyles.Integer, Es, out var n) ? n : null;

    internal static DateTime? Fecha(string? t) => Formatos.FechaONula(t);
}

/// <summary>Concepto de gasto con su casilla «a cargo del arrendatario».</summary>
public sealed class GastoVM : ModeloVista
{
    private readonly FichaContratoVM _ficha;
    private bool _marcado;

    internal GastoVM(FichaContratoVM ficha, ConceptoGasto c)
    {
        _ficha = ficha;
        Concepto = c;
    }

    public ConceptoGasto Concepto { get; }
    public string Texto => Concepto.Codigo;
    public bool Marcado { get => _marcado; set { if (Fijar(ref _marcado, value)) _ficha.Cambiado(); } }
    internal void Cargar(bool m) { _marcado = m; Avisar(nameof(Marcado)); }
}
