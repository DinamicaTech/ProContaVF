using System.Collections.ObjectModel;
using System.Windows.Input;
using ProConta.Facturacion.Contratos;
using ProConta.Seguridad.Permisos;
using ProConta.UI.Base.Comandos;
using ProConta.UI.Base.Contenedor;
using ProConta.UI.Base.Controles;
using ProConta.UI.Base.Formato;
using ProConta.UI.Base.Modelos;

namespace ProConta.Facturacion.UI.VistaModelos;

/// <summary>Fila del listado de contratos.</summary>
public sealed class FilaContratoVM(ResumenContrato datos) : ModeloVista
{
    public ResumenContrato Datos { get; } = datos;
    public int Id => Datos.Id;
    public string Codigo => Datos.Rotulo;
    public string Tipo => Datos.Tipo;
    public string Arrendatarios => Datos.Arrendatarios.Length > 0 ? Datos.Arrendatarios : "Sin arrendatario";
    public string Activo => Datos.Activo.Length > 0 ? Datos.Activo : "—";
    public DateTime? InicioOrden => Datos.FechaInicio;
    public string Inicio => Datos.FechaInicio is { } d ? Formatos.Fecha(d) : "—";
    public DateTime? VencimientoOrden => Datos.FechaVencimiento;
    public string Vencimiento => Datos.FechaVencimiento is { } d ? Formatos.Fecha(d) : "—";
    public decimal RentaOrden => Datos.Renta ?? 0m;
    public string Renta => Datos.Renta is decimal r ? Formatos.Importe(r) : "—";
    public string Estado => Datos.EstaDeBaja ? $"De baja desde el {(Datos.FechaBaja is { } b ? Formatos.Fecha(b) : "—")}"
        : Datos.EsBaja && Datos.BajaConfirmada ? "Baja confirmada"
        : Datos.EsBaja ? (Datos.FechaGeneracion is not null ? "Baja sin confirmar (acuerdo generado)" : "Baja sin confirmar")
        : Datos.IdAcuerdoBaja is not null ? "Baja en preparación"
        : Datos.Estado == EstadosContrato.Firmado ? "Firmado"
        : Datos.Estado == EstadosContrato.Generado ? "Generado" : Datos.FechaGeneracion is not null ? "Borrador (generado con datos pendientes)" : "Borrador";
    /// <summary>En un acuerdo de baja, la fecha de efecto de la baja.</summary>
    public string Baja => (Datos.FechaBaja ?? Datos.FechaEfectoBaja) is { } f ? Formatos.Fecha(f) : "—";
    public DateTime? BajaOrden => Datos.FechaBaja ?? Datos.FechaEfectoBaja;
    public string Generado => Datos.FechaGeneracion is { } g ? Formatos.Fecha(g) : "—";
    public string Programada => Datos.Programada.Length > 0 ? Datos.Programada : "—";

    public bool Contiene(string texto) =>
        string.IsNullOrWhiteSpace(texto) || new[] { Codigo, Tipo, Datos.Arrendatarios, Datos.Activo, Programada }
            .Any(c => c?.Contains(texto.Trim(), StringComparison.CurrentCultureIgnoreCase) == true);
}

/// <summary>
/// Pantalla Facturación › Contratos (facturacion/contratos/ficha-contratos): los contratos de alquiler de la sociedad. «Nuevo contrato» en la
/// cabecera; las acciones sobre lo seleccionado (abrir, generar el documento, ver la programada, eliminar) en el menú contextual.
/// </summary>
public sealed class ListadoContratosVM : ModeloVista, IPestanaTrabajo
{
    private readonly ModuloFacturacion _modulo;
    private readonly ServicioContratos _servicio;
    private List<FilaContratoVM> _todas = [];
    private object? _vista;
    private EstadoVista _estado = EstadoVista.Cargando;
    private string _mensajeEstado = "";
    private FilaContratoVM? _activa;
    private IReadOnlyList<FilaContratoVM> _seleccion = [];
    private string _texto = "";
    private bool _puedeEditar;
    private int _cargas;

    internal ListadoContratosVM(ModuloFacturacion modulo, ServicioContratos servicio)
    {
        _modulo = modulo;
        _servicio = servicio;
        NuevoCommand = new ComandoDelegado(() => _modulo.NuevoContrato(), () => _puedeEditar);
        AbrirCommand = new ComandoDelegado(() => { if (Ambito.Count == 1) _modulo.AbrirContrato(Ambito[0].Id); }, () => Ambito.Count == 1);
        GenerarCommand = new ComandoDelegado(() => _ = GenerarAsync(), () => _puedeEditar && Ambito.Count > 0);
        CertificadoEmpadronamientoCommand = new ComandoDelegado(() => { if (Ambito.Count == 1) _modulo.CertificadoEmpadronamientoContrato(Ambito[0].Id); },
            () => _puedeEditar && Ambito.Count == 1 && Ambito[0].Datos.IdContratoOrigen is null && Ambito[0].Datos.Estado != EstadosContrato.Baja);
        VerProgramadaCommand = new ComandoDelegado(() => { if (Ambito is [{ Datos.IdFacturaProgramada: int p }]) _modulo.AbrirProgramada(p); },
            () => Ambito is [{ Datos.IdFacturaProgramada: not null }]);
        EliminarCommand = new ComandoDelegado(() => _ = EliminarAsync(), () => _puedeEditar && Ambito.Count > 0);
        DarDeBajaCommand = new ComandoDelegado(() => { if (Ambito is [{ Datos.EsBaja: false } f]) _modulo.DarDeBajaContrato(f.Id); }, () => _puedeEditar && Ambito is [{ Datos.EsBaja: false }]);
        RefrescarCommand = new ComandoDelegado(() => _ = CargarAsync());
        LimpiarFiltrosCommand = new ComandoDelegado(() => Texto = "", () => _texto.Length > 0);
    }

    // ---------- pestaña ----------

    public string Titulo => "Contratos";
    public string Ayuda => $"Contratos de alquiler de {_modulo.Servicios.RazonSocial}";
    public string Icono => "doc";
    public bool TieneCambios => false;
    public bool GuardadoFallido => false;
    public object Vista => _vista ??= new Vistas.VistaListadoContratos { DataContext = this };
    public IReadOnlyList<string> DescribirCambios() => [];
    public Task<bool> GuardarAsync() => Task.FromResult(true);
    public void Descartar() { }
    public void AlCerrar() => _modulo.ContratosCerrado();

    // ---------- estado ----------

    public EstadoVista Estado { get => _estado; private set => Fijar(ref _estado, value); }
    public string TituloEstado => Estado switch
    {
        EstadoVista.Vacio => _todas.Count == 0 ? "Aún no hay contratos de alquiler en esta sociedad" : "Ningún contrato cumple la búsqueda",
        EstadoVista.Error => "No he podido leer los contratos",
        EstadoVista.Cargando => "Leyendo contratos…",
        _ => "",
    };
    public string MensajeEstado { get => _mensajeEstado; private set => Fijar(ref _mensajeEstado, value); }
    public string? AccionEstado => Estado switch
    {
        EstadoVista.Vacio when _todas.Count == 0 => _puedeEditar ? "Nuevo contrato" : null,
        EstadoVista.Vacio => "Quitar la búsqueda",
        EstadoVista.Error => "Reintentar",
        _ => null,
    };
    public ICommand? ComandoEstado => Estado switch
    {
        EstadoVista.Vacio when _todas.Count == 0 => NuevoCommand,
        EstadoVista.Vacio => LimpiarFiltrosCommand,
        EstadoVista.Error => RefrescarCommand,
        _ => null,
    };

    public string Texto { get => _texto; set { if (Fijar(ref _texto, value ?? "")) Filtrar(); } }
    public bool HayFiltros => _texto.Length > 0;

    public ObservableCollection<FilaContratoVM> Filas { get; } = [];
    public FilaContratoVM? Activa { get => _activa; set { if (Fijar(ref _activa, value)) CommandManager.InvalidateRequerySuggested(); } }

    public void CambiarSeleccion(IReadOnlyList<FilaContratoVM> seleccion)
    {
        _seleccion = seleccion;
        Avisar(nameof(Pie), nameof(TextoGenerar), nameof(TextoEliminar), nameof(TextoDarDeBaja));
        CommandManager.InvalidateRequerySuggested();
    }

    private IReadOnlyList<FilaContratoVM> Ambito => _seleccion.Count > 0 ? _seleccion : _activa is null ? [] : [_activa];
    private static string ConCuenta(string texto, int n) => n > 1 ? $"{texto} ({n})" : texto;
    public string TextoGenerar => ConCuenta("Generar el documento en PDF", Ambito.Count);
    public string TextoEliminar => ConCuenta("Eliminar", Ambito.Count);
    public string TextoDarDeBaja => Ambito is [{ Datos.IdAcuerdoBaja: not null }] ? "Abrir su acuerdo de baja" : "Dar de baja…";

    public string Pie
    {
        get
        {
            var texto = Filas.Count == _todas.Count ? Formatos.Plural(Filas.Count, "contrato", "contratos") : $"{Formatos.Plural(Filas.Count, "contrato", "contratos")} de {Formatos.Recuento(_todas.Count)}";
            if (_seleccion.Count > 1) texto += $" · {_seleccion.Count} seleccionados";
            var borradores = _todas.Count(f => f.Datos.Estado == EstadosContrato.Borrador);
            return borradores > 0 ? $"{texto} · {Formatos.Plural(borradores, "borrador", "borradores")}" : texto;
        }
    }

    public ICommand NuevoCommand { get; }
    public ICommand AbrirCommand { get; }
    public ICommand GenerarCommand { get; }
    public ICommand VerProgramadaCommand { get; }
    /// <summary>«Certificado de empadronamiento…» (facturacion/contratos/certificado-empadronamiento): solo con un contrato de alta que no esté de baja.</summary>
    public ICommand CertificadoEmpadronamientoCommand { get; }
    public ICommand EliminarCommand { get; }
    public ICommand DarDeBajaCommand { get; }
    public ICommand RefrescarCommand { get; }
    public ICommand LimpiarFiltrosCommand { get; }

    private void Filtrar()
    {
        var id = _activa?.Id;
        Filas.Clear();
        foreach (var f in _todas.Where(f => f.Contiene(_texto))) Filas.Add(f);
        Activa = Filas.FirstOrDefault(f => f.Id == id) ?? Filas.FirstOrDefault();
        Estado = Filas.Count == 0 ? EstadoVista.Vacio : EstadoVista.Contenido;
        MensajeEstado = _todas.Count == 0 ? "Crea el primero con «Nuevo contrato»: el documento sale de la biblioteca de cláusulas y de los datos del activo y de los terceros." : "Cambia o quita la búsqueda para ver más contratos.";
        Avisar(nameof(HayFiltros), nameof(Pie), nameof(TituloEstado), nameof(AccionEstado), nameof(ComandoEstado));
        CommandManager.InvalidateRequerySuggested();
    }

    public async Task CargarAsync(int? idActiva = null)
    {
        var carga = ++_cargas;
        if (_todas.Count == 0) Estado = EstadoVista.Cargando;
        try
        {
            _puedeEditar = await _modulo.Servicios.Facturas.PuedeAsync(Acciones.FacturasEditar);
            var filas = await _servicio.ListarAsync(_modulo.Servicios.Trabajo.IdSociedad);
            if (carga != _cargas) return;
            var activa = idActiva ?? _activa?.Id;
            _todas = filas.Select(f => new FilaContratoVM(f)).ToList();
            _activa = _todas.FirstOrDefault(f => f.Id == activa);
            Filtrar();
        }
        catch (Exception ex) when (ex is ProConta.Datos.Persistencia.ExcepcionDatos or InvalidOperationException)
        {
            Estado = EstadoVista.Error;
            MensajeEstado = ex is ProConta.Datos.Persistencia.ExcepcionDatos d ? d.Error.TextoOperador()
                : ProConta.Datos.Persistencia.ErrorDeExcepcion.Texto(ex, "No he podido leer los contratos.", "Ha fallado algo inesperado al leerlos.", "Pulsa «Reintentar»; si se repite, avisa a quien te da soporte.");
            Avisar(nameof(TituloEstado), nameof(AccionEstado), nameof(ComandoEstado));
        }
    }

    private async Task GenerarAsync()
    {
        var ids = Ambito.Select(f => (f.Id, f.Codigo)).ToList();
        var abiertos = new List<string>();
        var errores = new List<ProConta.Nucleo.Resultados.Error>();
        var borradores = 0;
        foreach (var (id, codigo) in ids)
        {
            var r = await _servicio.GenerarAsync(id, FormatoContrato.Pdf, _modulo.Servicios.Actor, _modulo.Servicios.Trabajo);
            if (!r.EsCorrecto) { errores.AddRange(r.Errores); continue; }
            if (r.Valor.Borrador) borradores++;
            abiertos.AddRange(r.Valor.Rutas);
        }
        if (ids.Count == 1 && abiertos.Count > 0) _modulo.Dialogos.AbrirArchivo(abiertos[0]);
        if (errores.Count > 0) _modulo.Dialogos.MostrarErrores("No he podido generar algún contrato", errores);
        else _modulo.Avisar(ids.Count == 1
            ? (borradores > 0 ? "Documento generado como BORRADOR: le faltan datos (ábrelo y mira la pestaña «Faltan»)." : "Documento generado y guardado en Documentos.")
            : $"{Formatos.Plural(abiertos.Count, "documento generado", "documentos generados")} y guardados en Documentos" + (borradores > 0 ? $"; {borradores} como BORRADOR porque les faltan datos." : "."));
        await CargarAsync();
    }

    private async Task EliminarAsync()
    {
        var filas = Ambito.ToList();
        var texto = filas.Count == 1 ? $"¿Elimino el contrato {filas[0].Codigo} de {filas[0].Arrendatarios}?" : $"¿Elimino {filas.Count} contratos?";
        var opcion = _modulo.Dialogos.Preguntar("Eliminar contratos", texto,
            ["Su factura programada, los documentos generados y sus tareas (ya sin vínculo) se quedan: elimínalos desde sus pantallas si ya no los quieres.", "Esto no se puede deshacer."],
            new OpcionMensaje("Eliminar", "Elimina los contratos seleccionados"), new OpcionMensaje("Cancelar", "No elimina nada", Principal: true, Cancelar: true));
        if (opcion != 0) return;
        var errores = new List<ProConta.Nucleo.Resultados.Error>();
        foreach (var f in filas)
        {
            var c = await _servicio.CargarAsync(f.Id);
            if (c is null) continue;
            var r = await _servicio.EliminarAsync(f.Id, c.Version);
            if (!r.EsCorrecto) errores.AddRange(r.Errores);
            else _modulo.ContratoEliminado(f.Id);
        }
        if (errores.Count > 0) _modulo.Dialogos.MostrarErrores("No he podido eliminar algún contrato", errores);
        await CargarAsync();
    }
}
