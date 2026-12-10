using System.Collections.ObjectModel;
using System.Windows.Input;
using ProConta.Facturacion.Programadas.Revision;
using ProConta.Seguridad.Permisos;
using ProConta.UI.Base.Comandos;
using ProConta.UI.Base.Contenedor;
using ProConta.UI.Base.Controles;
using ProConta.UI.Base.Formato;
using ProConta.UI.Base.Modelos;

namespace ProConta.Facturacion.UI.VistaModelos;

/// <summary>Fila de la lista de revisiones IPC/IRAV.</summary>
public sealed class FilaRevisionVM(FilaRevision datos) : ModeloVista
{
    public FilaRevision Datos { get; } = datos;
    public RevisionRenta R => Datos.Revision;
    public int Id => Datos.IdRevisionRenta;
    public string Cliente => Datos.Cliente;
    public string Inmueble => Datos.Inmueble;
    public string Indice => R.Indice;
    public DateTime Revision => R.FechaEfecto;
    public string TextoRevision => Formatos.Fecha(R.FechaEfecto);
    public string Aviso => FormasAviso.Texto(R.FormaAviso);
    public DateTime? AvisarAntesDel => R.Estado == EstadosRevision.PorAvisar ? Datos.AvisarAntesDel : null;
    public string TextoAvisarAntes => AvisarAntesDel is { } d ? Formatos.Fecha(d) : "—";
    public decimal RentaActual => Datos.RentaActual;
    public string TextoRentaActual => Formatos.Importe(Datos.RentaActual);
    public decimal? Porcentaje => R.Estado == EstadosRevision.Aplazada ? null : R.Porcentaje;
    public string TextoPorcentaje => Porcentaje is decimal p ? CalculoRevision.TextoPorcentaje(p) : R.Estado == EstadosRevision.Aplazada ? "—" : "sin índice";
    public decimal? RentaNueva => R.Estado == EstadosRevision.Aplazada || R.Porcentaje is null ? null : Datos.RentaNueva;
    public string TextoRentaNueva => RentaNueva is decimal n ? Formatos.Importe(n) : "—";
    public string Estado => Datos.TextoEstado;
    /// <summary>Por avisar con el plazo legal pasado: se destaca.</summary>
    public bool FueraDePlazo => Datos.FueraDePlazo;
    public bool Baja => R.Porcentaje < 0m;

    public bool Contiene(string texto) =>
        string.IsNullOrWhiteSpace(texto) || new[] { Cliente, Inmueble, Datos.RotuloProgramada, Indice }.Any(c => c?.Contains(texto.Trim(), StringComparison.CurrentCultureIgnoreCase) == true);
}

/// <summary>Una vista del raíl izquierdo: su nombre y cuántas revisiones tiene.</summary>
public sealed class VistaRevisionVM(string clave, string texto, Func<FilaRevisionVM, bool> filtro, string ayuda) : ModeloVista
{
    private int _cuenta;
    public string Clave { get; } = clave;
    public string Texto { get; } = texto;
    public string Ayuda { get; } = ayuda;
    public Func<FilaRevisionVM, bool> Filtro { get; } = filtro;
    public int Cuenta { get => _cuenta; set => Fijar(ref _cuenta, value); }
}

/// <summary>Línea de la programada en el detalle: «Revisa» se cambia solo para esta revisión.</summary>
public sealed class LineaRevisionVM(RevisionesRentaVM vm, LineaRevision linea, bool editable) : ModeloVista
{
    public LineaRevision L { get; } = linea;
    public string Concepto => L.Concepto;
    public string Iva => L.TipoIva == 0m ? "Exento" : $"{Texto.Porcentaje(L.TipoIva)} %";
    public string PrecioActual => Formatos.Importe(L.PrecioAnterior);
    public string PrecioNuevo => Formatos.Importe(L.PrecioNuevo);
    public string Diferencia => Formatos.Importe(L.PrecioNuevo - L.PrecioAnterior);
    public bool Editable { get; } = editable && !linea.EsSuplido;
    public string AyudaRevisa => L.EsSuplido ? "Los suplidos nunca se revisan" : Editable ? "Desmarcada, la línea conserva su precio en esta revisión (solo en esta)" : "La revisión ya no está pendiente: para cambiar su importe usa «Modificar incremento…»";
    public bool Revisa
    {
        get => L.Revisa;
        set { if (value != L.Revisa && Editable) _ = vm.CambiarRevisaAsync(L.NumeroLinea, value); }
    }
}

/// <summary>
/// Pantalla Facturación › «Revisiones IPC/IRAV» (facturacion/contratos 2026-12-04 19:12, maqueta v2): a la izquierda las vistas
/// (Para tramitar, Por avisar, Fuera de plazo, Avisadas, Aplicadas este año, Aplazadas, Todas); arriba el último IPC e IRAV del INE
/// con «Volver a consultar»; la lista de revisiones con selección múltiple y, debajo, el detalle de la activa con sus líneas y el
/// correo o el texto corto del aviso. Las acciones sobre la selección van en el menú contextual; «Enviar los avisos por correo (n)»,
/// en la cabecera. Permiso: FACTURAS.EDITAR.
/// </summary>
public sealed class RevisionesRentaVM : ModeloVista, IPestanaTrabajo
{
    private readonly ModuloFacturacion _modulo;
    private readonly ServiciosFacturacion _s;
    private readonly AccionesRevisiones _acciones;
    private List<FilaRevisionVM> _todas = [];
    private object? _vista;
    private EstadoVista _estado = EstadoVista.Cargando;
    private string _mensajeEstado = "";
    private FilaRevisionVM? _activa;
    private IReadOnlyList<FilaRevisionVM> _seleccion = [];
    private VistaRevisionVM _vistaElegida;
    private string _texto = "";
    private bool _puedeEditar;
    private bool _ocupado;
    private int _cargas;
    private EstadoIndices? _indices;
    private (string Para, string Asunto, string Cuerpo, string Corto, string? Error)? _textos;

    internal RevisionesRentaVM(ModuloFacturacion modulo)
    {
        _modulo = modulo;
        _s = modulo.Servicios;
        _acciones = new AccionesRevisiones(modulo);
        var hoy = DateTime.Today;
        Vistas =
        [
            new("tramitar", "Para tramitar", f => f.R.Pendiente, "Por avisar, fuera de plazo y avisadas: las que aún no se han aplicado"),
            new("poravisar", "Por avisar", f => f.R.Estado == EstadosRevision.PorAvisar && !f.FueraDePlazo, "Por avisar y todavía a tiempo (30 días antes de la fecha de efecto)"),
            new("tarde", "Fuera de plazo", f => f.FueraDePlazo, "Por avisar con el plazo legal ya pasado: avísalas a mano o aplázalas un mes"),
            new("avisadas", "Avisadas", f => f.R.Estado == EstadosRevision.Avisada, "Avisadas y pendientes de su fecha de efecto: se aplican solas"),
            new("aplicadas", "Aplicadas este año", f => f.R.Estado == EstadosRevision.Aplicada && f.R.FechaEfecto.Year == hoy.Year, "Ya aplicadas en una factura con fecha de efecto de este año"),
            new("aplazadas", "Aplazadas", f => f.R.Estado == EstadosRevision.Aplazada, "Aplazadas un año: esa anualidad no se revisa"),
            new("todas", "Todas", _ => true, "Todas las revisiones de la empresa"),
        ];
        _vistaElegida = Vistas[0];

        RefrescarCommand = new ComandoDelegado(() => _ = CargarAsync());
        ConsultarIneCommand = new ComandoDelegado(() => _ = ConsultarIneAsync(), () => !_ocupado);
        EnviarAvisosCommand = new ComandoDelegado(() => _ = Ejecutar(() => _acciones.EnviarCorreosAsync(PorAvisarCorreo.Select(f => f.Datos).ToList())), () => _puedeEditar && !_ocupado && PorAvisarCorreo.Count > 0);
        EnviarSeleccionCommand = new ComandoDelegado(() => _ = Ejecutar(() => _acciones.EnviarCorreosAsync(Ambito.Select(f => f.Datos).ToList())), () => _puedeEditar && !_ocupado && Ambito.Any(f => f.R.Pendiente && f.R.FormaAviso == FormasAviso.Correo));
        MarcarAvisadaCommand = new ComandoDelegado(() => _ = Ejecutar(() => _acciones.MarcarAvisadaAsync(Ids(f => f.R.Estado != EstadosRevision.Aplazada))), () => _puedeEditar && !_ocupado && Ambito.Any(f => f.R.Estado != EstadosRevision.Aplazada));
        AplazarAnioCommand = new ComandoDelegado(() => _ = Ejecutar(() => _acciones.AplazarUnAnioAsync(Ids(f => f.R.Estado != EstadosRevision.Aplazada), Ambito.Count(f => f.R.Estado == EstadosRevision.Aplicada))),
            () => _puedeEditar && !_ocupado && Ambito.Any(f => f.R.Estado != EstadosRevision.Aplazada));
        AplazarMesCommand = new ComandoDelegado(() => _ = Ejecutar(() => _acciones.AplazarUnMesAsync(Ids(f => f.R.Estado != EstadosRevision.Aplazada))), () => _puedeEditar && !_ocupado && Ambito.Any(f => f.R.Estado != EstadosRevision.Aplazada));
        ModificarCommand = new ComandoDelegado(() => _ = Ejecutar(() => _acciones.ModificarAsync(Ids(f => f.R.Estado != EstadosRevision.Aplazada), Ambito.Count == 1 ? Ambito[0].R.Porcentaje : null, DetalleModificar)),
            () => _puedeEditar && !_ocupado && Ambito.Any(f => f.R.Estado != EstadosRevision.Aplazada));
        AbrirProgramadaCommand = new ComandoDelegado(() => { if (Ambito.Count == 1) _modulo.AbrirProgramada(Ambito[0].Datos.IdFacturaProgramada); }, () => Ambito.Count == 1);
        CopiarTextoCommand = new ComandoDelegado(CopiarTexto, () => _textos is { Error: null } && _activa is not null);
        LimpiarFiltrosCommand = new ComandoDelegado(() => { Texto = ""; VistaElegida = Vistas[0]; }, () => _texto.Length > 0 || _vistaElegida != Vistas[0]);
    }

    // ---------- pestaña ----------

    public string Titulo => "Revisiones IPC/IRAV";
    public string Ayuda => $"Revisión anual de las rentas de {_s.RazonSocial} con el IPC o el IRAV";
    public string Icono => "doc";
    public bool TieneCambios => false;
    public bool GuardadoFallido => false;
    public object Vista => _vista ??= new Vistas.VistaRevisionesRenta { DataContext = this };
    public IReadOnlyList<string> DescribirCambios() => [];
    public Task<bool> GuardarAsync() => Task.FromResult(true);
    public void Descartar() { }
    public void AlCerrar() => _modulo.RevisionesCerrado();

    // ---------- estado ----------

    public EstadoVista Estado { get => _estado; private set => Fijar(ref _estado, value); }
    public string TituloEstado => Estado switch
    {
        EstadoVista.Vacio => _todas.Count == 0 ? "Aún no hay revisiones de renta" : "No hay revisiones en esta vista",
        EstadoVista.Error => "No he podido leer las revisiones de renta",
        EstadoVista.Cargando => "Leyendo las revisiones de renta…",
        _ => "",
    };
    public string MensajeEstado { get => _mensajeEstado; private set => Fijar(ref _mensajeEstado, value); }
    public string? AccionEstado => Estado switch { EstadoVista.Error => "Reintentar", EstadoVista.Vacio when _todas.Count > 0 => "Ver todas", _ => null };
    public ICommand? ComandoEstado => Estado switch { EstadoVista.Error => RefrescarCommand, EstadoVista.Vacio when _todas.Count > 0 => LimpiarFiltrosCommand, _ => null };

    // ---------- índices del INE ----------

    public string TextoIpc => _indices?.Ipc is { } d ? $"IPC general, variación anual de {CalculoRevision.TextoMes(d.Mes)}: {CalculoRevision.TextoPorcentaje(d.Porcentaje)}" : "IPC: sin consultar";
    public string TextoIrav => _indices?.Irav is { } d ? $"IRAV de {CalculoRevision.TextoMes(d.Mes)}: {CalculoRevision.TextoPorcentaje(d.Porcentaje)}" : "IRAV: sin consultar";
    public string TextoConsulta => _indices?.UltimaConsulta is DateTime c
        ? $"INE, consultado {(c.Date == DateTime.Today ? "hoy" : "el " + Formatos.Fecha(c))} a las {c:HH:mm}"
        : "Aún no se ha consultado el INE";
    public string? ErrorIne => _indices?.Error is { } e ? $"No he podido consultar el INE: {e} Pulsa «Volver a consultar» más tarde o escribe el porcentaje con «Modificar incremento…»." : null;

    private async Task ConsultarIneAsync()
    {
        Ocupado = true;
        try
        {
            _indices = await _s.Revisiones!.ConsultarIndicesAsync(forzar: true);
            await _s.Revisiones.PrepararAsync(_s.Trabajo.IdSociedad, _s.Actor);
            if (_indices.Error is null) _modulo.Avisar($"Índices del INE al día: {TextoIpc} · {TextoIrav}.");
        }
        catch (Exception ex) when (ex is ProConta.Datos.Persistencia.ExcepcionDatos or InvalidOperationException)
        {
            _indices = (_indices ?? new EstadoIndices(null, null, null, null)) with { Error = ProConta.Datos.Persistencia.ErrorDeExcepcion.Texto(ex, "no he podido guardar los índices que ha devuelto.",
                "La base de datos no ha respondido o el INE ha devuelto datos que no entiendo.", "") };
        }
        finally { Ocupado = false; }
        await CargarAsync(preparar: false);
    }

    // ---------- filtros y vistas ----------

    public IReadOnlyList<VistaRevisionVM> Vistas { get; }
    public VistaRevisionVM VistaElegida { get => _vistaElegida; set { if (value is not null && Fijar(ref _vistaElegida, value)) Filtrar(); } }
    public string Texto { get => _texto; set { if (Fijar(ref _texto, value ?? "")) Filtrar(); } }

    private void Filtrar()
    {
        var id = _activa?.Id;
        Filas.Clear();
        foreach (var f in _todas.Where(f => _vistaElegida.Filtro(f) && f.Contiene(_texto))) Filas.Add(f);
        foreach (var v in Vistas) v.Cuenta = _todas.Count(v.Filtro);
        Activa = Filas.FirstOrDefault(f => f.Id == id) ?? Filas.FirstOrDefault();
        Estado = Filas.Count == 0 ? EstadoVista.Vacio : EstadoVista.Contenido;
        MensajeEstado = _todas.Count == 0
            ? "Elige el índice (IPC o IRAV) y la próxima revisión en la ficha de cada programada: el programa prepara su revisión 50 días antes."
            : "Elige otra vista a la izquierda o quita la búsqueda.";
        Avisar(nameof(Pie), nameof(TituloEstado), nameof(AccionEstado), nameof(ComandoEstado), nameof(TextoEnviarAvisos));
        CommandManager.InvalidateRequerySuggested();
    }

    // ---------- filas, selección y activa ----------

    public ObservableCollection<FilaRevisionVM> Filas { get; } = [];

    public FilaRevisionVM? Activa
    {
        get => _activa;
        set
        {
            if (!Fijar(ref _activa, value)) return;
            _textos = null;
            AvisarDetalle();
            _ = CargarTextosAsync(value);
            CommandManager.InvalidateRequerySuggested();
        }
    }

    /// <summary>Selección de la tabla (la mantiene la vista): el ámbito de las acciones del menú contextual.</summary>
    public void CambiarSeleccion(IReadOnlyList<FilaRevisionVM> seleccion)
    {
        _seleccion = seleccion;
        Avisar(nameof(Pie), nameof(AvisoSeleccion), nameof(TextoEnviarSeleccion), nameof(TextoAplazarAnio), nameof(TextoAplazarMes), nameof(TextoModificar), nameof(TextoMarcarAvisada));
        CommandManager.InvalidateRequerySuggested();
    }

    private IReadOnlyList<FilaRevisionVM> Ambito => _seleccion.Count > 0 ? _seleccion : _activa is null ? [] : [_activa];
    private List<int> Ids(Func<FilaRevisionVM, bool> filtro) => Ambito.Where(filtro).Select(f => f.Id).ToList();
    private List<FilaRevisionVM> PorAvisarCorreo => _todas.Where(f => f.R.Estado == EstadosRevision.PorAvisar && f.R.FormaAviso == FormasAviso.Correo && f.R.Porcentaje is not null).ToList();

    private static string ConCuenta(string texto, int n) => n > 1 ? $"{texto} ({n})" : texto;
    public string TextoEnviarAvisos => $"Enviar los avisos por correo ({PorAvisarCorreo.Count})";
    public string TextoEnviarSeleccion => ConCuenta("Enviar el aviso por correo", Ambito.Count(f => f.R.Pendiente && f.R.FormaAviso == FormasAviso.Correo));
    public string TextoMarcarAvisada => ConCuenta("Marcar como avisado a mano…", Ambito.Count(f => f.R.Estado != EstadosRevision.Aplazada));
    public string TextoAplazarAnio => ConCuenta("Aplazar un año…", Ambito.Count(f => f.R.Estado != EstadosRevision.Aplazada));
    public string TextoAplazarMes => ConCuenta("Aplazar un mes…", Ambito.Count(f => f.R.Estado != EstadosRevision.Aplazada));
    public string TextoModificar => ConCuenta("Modificar incremento…", Ambito.Count(f => f.R.Estado != EstadosRevision.Aplazada));

    private string DetalleModificar => Ambito.Count == 1
        ? $"{Ambito[0].Cliente} · {Ambito[0].Indice} {(Ambito[0].R.MesIndice is DateTime m ? CalculoRevision.TextoMes(m) : "")}: {Ambito[0].TextoPorcentaje} · renta actual {Ambito[0].TextoRentaActual}."
        : $"{Ambito.Count} revisiones: se les pone a todas el mismo porcentaje.";

    public string Pie
    {
        get
        {
            var porAvisar = _todas.Where(f => f.R.Estado == EstadosRevision.PorAvisar && f.R.Porcentaje is not null).ToList();
            var subida = porAvisar.Sum(f => f.Datos.RentaNueva - f.Datos.RentaActual);
            var texto = Formatos.Plural(Filas.Count, "revisión", "revisiones");
            if (_seleccion.Count > 1) texto += $" · {_seleccion.Count} seleccionadas";
            return porAvisar.Count == 0 ? texto : $"{texto} · subida de cada recibo de las por avisar: {Formatos.Importe(subida)} sin IVA";
        }
    }

    public string? AvisoSeleccion => _seleccion.Count > 1 && _activa is not null ? $"{_seleccion.Count} revisiones seleccionadas: el menú contextual actúa sobre todas. El detalle es de {_activa.Cliente}." : null;

    // ---------- detalle ----------

    private FilaRevisionVM? A => _activa;
    public bool HayDetalle => A is not null;
    public string DetalleTitulo => A?.Cliente ?? "";
    public string DetalleEstado => A?.Estado ?? "";
    public string DetalleSubtitulo => A is null ? "" : string.Join(" · ", new[] { A.Inmueble, A.Datos.RotuloProgramada, A.Datos.Programada?.Periodicidad.Texto,
        A.Datos.Programada?.ProximaCalculada is DateTime p ? "próxima emisión " + Formatos.Fecha(p) : null }.Where(x => !string.IsNullOrWhiteSpace(x)));
    public string DetalleIndice => A is null ? "" : $"{A.Indice} {(A.R.MesIndice is DateTime m ? CalculoRevision.TextoMes(m) : A.R.Porcentaje is null ? "sin publicar" : "escrito a mano")}: {A.TextoPorcentaje}";
    public string DetalleAviso => A is null ? "" : A.R.FormaAviso == FormasAviso.Mano ? "A mano (WhatsApp, carta…)" : _textos is { Error: null } t ? "Correo a " + t.Para : "Correo";
    public string DetalleEfecto => A is null ? "" : $"{Formatos.Fecha(A.R.FechaEfecto)}{(A.R.FechaEfecto != A.R.FechaRevision ? $" (aplazada desde el {Formatos.Fecha(A.R.FechaRevision)})" : " (mes de revisión, a día 1)")}";
    public string DetalleAvisarAntes => A is null ? "" : A.R.Estado == EstadosRevision.PorAvisar ? Formatos.Fecha(A.Datos.AvisarAntesDel) + (A.FueraDePlazo ? " · plazo pasado" : "") : "—";
    public string DetalleSeAplica => A?.Datos.TextoSeAplica ?? "";
    public string? DetalleAvisado => A?.R.FechaAviso is DateTime d ? $"{Formatos.Fecha(d)} · {A.R.MedioAviso}" : null;
    public IReadOnlyList<LineaRevisionVM> DetalleLineas => A is null ? [] : A.Datos.Lineas.Select(l => new LineaRevisionVM(this, l, _puedeEditar && A.R.Pendiente)).ToList();
    public string DetalleTotalActual => A is null ? "" : Formatos.Importe(A.Datos.RentaActual);
    public string DetalleTotalNuevo => A is null ? "" : Formatos.Importe(A.Datos.RentaNueva);
    public string DetalleTotalDiferencia => A is null ? "" : Formatos.Importe(A.Datos.RentaNueva - A.Datos.RentaActual);
    public IReadOnlyList<string> DetalleHistorial => A?.R.LineasHistorial.Reverse().ToList() ?? [];

    /// <summary>Nota del detalle según el estado: qué pasa y qué se puede hacer.</summary>
    public string? DetalleNota
    {
        get
        {
            if (A is null) return null;
            var r = A.R;
            if (r.Porcentaje is null && r.Pendiente)
                return $"Aún no hay porcentaje del {r.Indice}: el INE no lo ha publicado o no se ha podido consultar. Pulsa «Volver a consultar» o escríbelo con «Modificar incremento…». Sin porcentaje, la factura sale con la renta actual.";
            if (A.FueraDePlazo)
                return $"El aviso debía salir antes del {Formatos.Fecha(A.Datos.AvisarAntesDel)} (30 días antes de la fecha de efecto). Avísalo igualmente o usa «Aplazar un mes…»: la renta nueva valdría desde el {Formatos.Fecha(r.FechaEfecto.AddMonths(1))}.";
            if (r.FormaAviso == FormasAviso.Mano && r.Estado == EstadosRevision.PorAvisar)
                return "Esta programada se avisa a mano (WhatsApp, carta…): copia el texto y envíaselo. Marcarla como avisada es opcional: el incremento se aplica igual.";
            if (r.Estado == EstadosRevision.Aplicada)
                return $"Ya aplicada en {A.Datos.FacturaAplicada ?? "una factura"}. «Aplazar» o «Modificar» la desaplican o la cambian en la programada, pero no tocan las facturas emitidas: el programa las lista para que hagas la rectificativa si hace falta.";
            if (r.Estado == EstadosRevision.Aplazada) return "Aplazada un año: esta anualidad no se revisa. El año que viene solo se aplica el índice de ese año.";
            return null;
        }
    }

    public bool EsCorreo => A?.R.FormaAviso == FormasAviso.Correo;
    public bool EsMano => A?.R.FormaAviso == FormasAviso.Mano;
    public string CorreoPara => _textos?.Para ?? "";
    public string CorreoAsunto => _textos?.Asunto ?? "";
    public string CorreoCuerpo => _textos?.Cuerpo ?? (A is null ? "" : "Preparando el texto…");
    public string TextoCorto => _textos?.Corto ?? (A is null ? "" : "Preparando el texto…");
    public string? ErrorTextos => _textos?.Error;

    private void AvisarDetalle() =>
        Avisar(nameof(HayDetalle), nameof(DetalleTitulo), nameof(DetalleEstado), nameof(DetalleSubtitulo), nameof(DetalleIndice), nameof(DetalleAviso), nameof(DetalleEfecto),
            nameof(DetalleAvisarAntes), nameof(DetalleSeAplica), nameof(DetalleAvisado), nameof(DetalleLineas), nameof(DetalleTotalActual), nameof(DetalleTotalNuevo),
            nameof(DetalleTotalDiferencia), nameof(DetalleHistorial), nameof(DetalleNota), nameof(EsCorreo), nameof(EsMano), nameof(CorreoPara), nameof(CorreoAsunto),
            nameof(CorreoCuerpo), nameof(TextoCorto), nameof(ErrorTextos), nameof(AvisoSeleccion), nameof(TextoEnviarSeleccion), nameof(TextoMarcarAvisada),
            nameof(TextoAplazarAnio), nameof(TextoAplazarMes), nameof(TextoModificar));

    /// <summary>El correo o el texto corto de la activa, tal como saldría (con la plantilla de la empresa y los emails del cliente).</summary>
    private async Task CargarTextosAsync(FilaRevisionVM? fila)
    {
        if (fila is null || _s.Revisiones is null) return;
        try
        {
            var textos = await _s.Revisiones.TextosAsync(_s.Trabajo.IdSociedad, fila.Id);
            string para = "";
            string? error = null;
            if (fila.R.FormaAviso == FormasAviso.Correo && fila.R.Pendiente)
            {
                var correo = await _s.Revisiones.PrepararCorreoAsync(_s.Trabajo.IdSociedad, _s.Trabajo.IdSociedadEjercicio, fila.Id);
                if (correo.EsCorrecto) para = string.Join(", ", correo.Valor.Destinatarios.Select(d => d.Direccion));
                else error = string.Join(" ", correo.Errores.Select(e => e.Mensaje + (e.AccionCorrectora is { } a ? " " + a : "")));
            }
            if (!ReferenceEquals(_activa, fila)) return;
            _textos = textos.EsCorrecto ? (para, textos.Valor.Asunto, textos.Valor.Cuerpo, textos.Valor.TextoCorto, error) : ("", "", "", "", textos.Errores[0].Mensaje);
        }
        catch (Exception ex) when (ex is ProConta.Datos.Persistencia.ExcepcionDatos or InvalidOperationException)
        {
            if (!ReferenceEquals(_activa, fila)) return;
            _textos = ("", "", "", "", ProConta.Datos.Persistencia.ErrorDeExcepcion.Texto(ex, "No he podido preparar el texto del aviso.",
                "Faltan datos del contrato o del inquilino, o la base de datos no ha respondido.",
                "Vuelve a seleccionar la revisión; si se repite, copia este aviso y pásalo a quien te da soporte."));
        }
        Avisar(nameof(DetalleAviso), nameof(CorreoPara), nameof(CorreoAsunto), nameof(CorreoCuerpo), nameof(TextoCorto), nameof(ErrorTextos));
        CommandManager.InvalidateRequerySuggested();
    }

    private void CopiarTexto()
    {
        if (_textos is not { Error: null } t || _activa is null) return;
        var texto = _activa.R.FormaAviso == FormasAviso.Mano ? t.Corto : $"{t.Asunto}\n\n{t.Cuerpo}";
        _modulo.Avisar(_modulo.Dialogos.CopiarTexto(texto) ? "Texto copiado: pégalo en WhatsApp, en el SMS o en la carta." : "No he podido copiar el texto: otro programa tiene ocupado el portapapeles. Vuelve a intentarlo.");
    }

    // ---------- carga ----------

    public bool Ocupado { get => _ocupado; private set { if (Fijar(ref _ocupado, value)) CommandManager.InvalidateRequerySuggested(); } }

    public async Task CargarAsync(bool preparar = true)
    {
        if (_s.Revisiones is null) return;
        var carga = ++_cargas;
        if (_todas.Count == 0) Estado = EstadoVista.Cargando;
        try
        {
            _puedeEditar = await _s.Facturas.PuedeAsync(Acciones.FacturasEditar);
            if (preparar && _puedeEditar) await _s.Revisiones.PrepararAsync(_s.Trabajo.IdSociedad, _s.Actor);
            _indices ??= await _s.Revisiones.IndicesAsync();
            var filas = await _s.Revisiones.ListarAsync(_s.Trabajo.IdSociedad);
            if (carga != _cargas) return;
            var activa = _activa?.Id;
            _todas = filas.Select(f => new FilaRevisionVM(f)).OrderBy(f => f.R.Pendiente ? 0 : 1).ThenBy(f => f.R.FechaEfecto).ThenBy(f => f.Cliente).ToList();
            _activa = null;
            Filas.Clear();
            Filtrar();
            Activa = Filas.FirstOrDefault(f => f.Id == activa) ?? Filas.FirstOrDefault();
            Avisar(nameof(TextoIpc), nameof(TextoIrav), nameof(TextoConsulta), nameof(ErrorIne));
        }
        catch (Exception ex) when (ex is ProConta.Datos.Persistencia.ExcepcionDatos or InvalidOperationException)
        {
            Estado = EstadoVista.Error;
            MensajeEstado = ex is ProConta.Datos.Persistencia.ExcepcionDatos d ? d.Error.TextoOperador()
                : ProConta.Datos.Persistencia.ErrorDeExcepcion.Texto(ex, "No he podido leer las revisiones de renta.", "Ha fallado algo inesperado al leerlas.", "Pulsa «Reintentar»; si se repite, avisa a quien te da soporte.");
            Avisar(nameof(TituloEstado), nameof(AccionEstado), nameof(ComandoEstado));
        }
    }

    // ---------- acciones ----------

    public ICommand RefrescarCommand { get; }
    public ICommand ConsultarIneCommand { get; }
    public ICommand EnviarAvisosCommand { get; }
    public ICommand EnviarSeleccionCommand { get; }
    public ICommand MarcarAvisadaCommand { get; }
    public ICommand AplazarAnioCommand { get; }
    public ICommand AplazarMesCommand { get; }
    public ICommand ModificarCommand { get; }
    public ICommand AbrirProgramadaCommand { get; }
    public ICommand CopiarTextoCommand { get; }
    public ICommand LimpiarFiltrosCommand { get; }

    private async Task Ejecutar(Func<Task<bool>> accion)
    {
        Ocupado = true;
        try
        {
            if (await accion()) _modulo.RevisionesCambiadas();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _modulo.Dialogos.MostrarErrores("No se ha podido hacer", [ProConta.Datos.Persistencia.ErrorDeExcepcion.Explicar(ex, "Revisiones.AccionFallida",
                "Ha fallado la acción sobre las revisiones de renta.", "Ha fallado algo inesperado al guardar; lo ya hecho en otras revisiones está guardado.",
                "Pulsa «Actualizar» para ver cómo han quedado; si se repite, pulsa «Copiar» y avisa a quien te da soporte.")]);
        }
        finally { Ocupado = false; }
        await CargarAsync(preparar: false);
    }

    /// <summary>Cambia «Revisa» de una línea solo para la revisión activa.</summary>
    internal async Task CambiarRevisaAsync(int numeroLinea, bool revisa)
    {
        if (_activa is null || _s.Revisiones is null) return;
        var r = await _s.Revisiones.CambiarRevisaAsync(_activa.Id, numeroLinea, revisa, _s.Actor);
        if (!r.EsCorrecto) _modulo.Dialogos.MostrarErrores("No se ha cambiado la línea", r.Errores);
        else if (r.Valor.Incidencias.Count > 0) _modulo.Dialogos.Preguntar("No se ha cambiado la línea", r.Valor.Incidencias[0], null, new OpcionMensaje("Entendido", "Cierra el aviso", Principal: true, Cancelar: true));
        await CargarAsync(preparar: false);
    }
}
