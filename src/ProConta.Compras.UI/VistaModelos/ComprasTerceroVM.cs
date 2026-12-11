using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Input;
using ProConta.Compras.Facturas;
using ProConta.Nucleo.Contexto;
using ProConta.UI.Base.Comandos;
using ProConta.UI.Base.Controles;
using ProConta.UI.Base.Formato;
using ProConta.UI.Base.Graficos;
using ProConta.UI.Base.Modelos;

namespace ProConta.Compras.UI.VistaModelos;

/// <summary>Fila de la pestaña Compras de la ficha del tercero: la factura recibida con su cuenta, su centro y sus importes.</summary>
public sealed class FilaCompraTerceroVM(FilaFacturaCompra datos, string centro) : ModeloVista
{
    private readonly FilaCompraVM _fila = new(datos);

    public FilaFacturaCompra Datos { get; } = datos;
    public int IdRegistro => Datos.IdRegistro;
    public string Fecha => _fila.Fecha;
    public DateTime? FechaOrden => Datos.Fecha;
    public string Numero => _fila.Numero;
    public string Fichero => Datos.NombreFichero;
    public string Cuenta => Datos.CuentaGasto ?? "";
    public string Centro { get; } = centro;
    public string Base => _fila.Base;
    public decimal BaseOrden => Datos.BaseImponible ?? 0m;
    public string Iva => Datos.CuotaIva is { } c ? Formatos.Importe(c) : "";
    public decimal IvaOrden => Datos.CuotaIva ?? 0m;
    public string Retencion => Datos.ImporteRetencion is { } r && r != 0m ? Formatos.Importe(r) : "";
    public decimal RetencionOrden => Datos.ImporteRetencion ?? 0m;
    public string Total => _fila.Total;
    public decimal TotalOrden => Datos.ImporteTotal ?? 0m;
    public string Estado => _fila.Estado;
    public string Asiento => _fila.Asiento;
    public bool PdfExiste => _fila.PdfExiste;
    public bool Contiene(string texto) => _fila.Contiene(texto) || Cuenta.Contains(texto.Trim(), StringComparison.Ordinal)
        || Centro.Contains(texto.Trim(), StringComparison.CurrentCultureIgnoreCase) || Total.Contains(texto.Trim(), StringComparison.Ordinal);
}

/// <summary>Opción del selector de ejercicios de la pestaña Compras.</summary>
public sealed class OpcionEjerciciosCompraVM(string texto, string ayuda, int? desde, int? hasta, Action<OpcionEjerciciosCompraVM> elegir) : ModeloVista
{
    private bool _marcada;
    public string Texto { get; } = texto;
    public string Ayuda { get; } = ayuda;
    public int? Desde { get; } = desde;
    public int? Hasta { get; } = hasta;
    public bool Marcada { get => _marcada; set { if (Fijar(ref _marcada, value) && value) elegir(this); } }
}

/// <summary>
/// Pestaña Compras de la ficha de un tercero proveedor o acreedor (terceros/pantallas 2026-12-01): sus facturas recibidas en la
/// sociedad de trabajo, con un resumen del gasto, la base por mes del ejercicio de trabajo frente al anterior y el aviso de las
/// facturas periódicas que faltan (compras/facturas-recurrentes-pendientes). Solo consulta: lo que se cambia se cambia en Facturas
/// recibidas, que «Abrir» muestra con la factura elegida.
/// </summary>
public sealed class ComprasTerceroVM : ModeloVista
{
    private readonly ModuloCompras _modulo;
    private readonly int _idTercero;
    private readonly IReadOnlyList<int> _idsProveedor;
    private readonly string? _nif;
    private readonly string _nombre;
    private List<FilaCompraTerceroVM> _todas = [];
    private IReadOnlyList<FilaCompraTerceroVM> _seleccion = [];
    private OpcionEjerciciosCompraVM? _ejercicios;
    private string _texto = "";
    private EstadoVista _estado = EstadoVista.Cargando;
    private string _mensajeEstado = "";
    private ResumenComprasTercero? _resumen;
    private DatosGrafico? _grafico;
    private string? _aviso;

    private ComprasTerceroVM(ModuloCompras modulo, int idTercero, IReadOnlyList<int> idsProveedor, string? nif, string nombre)
    {
        _modulo = modulo;
        _idTercero = idTercero;
        _idsProveedor = idsProveedor;
        _nif = nif;
        _nombre = nombre;
        AbrirCommand = new ComandoDelegado(() => { if (_seleccion is [var f]) _modulo.AbrirFactura(f.IdRegistro); }, () => _seleccion.Count == 1);
        AbrirPdfCommand = new ComandoDelegado(() => { if (_seleccion is [{ PdfExiste: true } f]) _modulo.Dialogos.Abrir(f.Datos.RutaPdf); }, () => _seleccion is [{ PdfExiste: true }]);
        AbrirCarpetaCommand = new ComandoDelegado(() => { if (_seleccion is [var f] && Path.GetDirectoryName(f.Datos.RutaPdf) is { Length: > 0 } d) _modulo.Dialogos.Abrir(d); },
            () => _seleccion is [{ Datos.RutaPdf.Length: > 0 }]);
        CopiarRutaCommand = new ComandoDelegado(() =>
        {
            if (_seleccion is not [var f]) return;
            _modulo.Avisar(_modulo.Dialogos.Copiar(f.Datos.RutaPdf) ? "Ruta del PDF copiada." : "Windows no ha dejado copiar la ruta; vuelve a intentarlo.");
        }, () => _seleccion is [{ Datos.RutaPdf.Length: > 0 }]);
        RefrescarCommand = new ComandoDelegado(() => _ = CargarAsync());
        VerEnRecibidasCommand = new ComandoDelegado(() => _modulo.VerDeProveedor(_nif ?? _nombre));
        VerRecurrentesCommand = new ComandoDelegado(_modulo.AbrirRecurrentes);
        var t = modulo.Servicios.Trabajo.Ejercicio;
        Ejercicios.Add(new OpcionEjerciciosCompraVM($"{t - 1} y {t}", $"Facturas de {t - 1} y {t}", t - 1, t, Elegir));
        Ejercicios.Add(new OpcionEjerciciosCompraVM($"{t}", $"Facturas de {t}", t, t, Elegir));
        Ejercicios.Add(new OpcionEjerciciosCompraVM($"{t - 1}", $"Facturas de {t - 1}", t - 1, t - 1, Elegir));
        Ejercicios.Add(new OpcionEjerciciosCompraVM("Todos", "Todas las facturas del proveedor en la sociedad, de todos los ejercicios", null, null, Elegir));
        Ejercicios[0].Marcada = true;
    }

    /// <summary>
    /// Crea la pestaña para el tercero y lee sus facturas; null si no es proveedor ni acreedor de la sociedad de trabajo (la ficha lo
    /// explica con un aviso y el acceso a Roles).
    /// </summary>
    internal static async Task<ComprasTerceroVM?> CrearAsync(ModuloCompras modulo, int idTercero, string nombre)
    {
        var s = modulo.Servicios;
        var proveedores = (await s.Facturas.ProveedoresAsync(s.Trabajo)).Where(p => p.IdTercero == idTercero).ToList();
        if (proveedores.Count == 0) return null;
        var nif = proveedores.Select(p => p.Nif).FirstOrDefault(n => !string.IsNullOrWhiteSpace(n));
        var vm = new ComprasTerceroVM(modulo, idTercero, proveedores.Select(p => p.IdProveedor).Distinct().ToList(), nif, nombre);
        await vm.CargarAsync();
        return vm;
    }

    // ---------- estado y filtros ----------

    public EstadoVista Estado { get => _estado; private set => Fijar(ref _estado, value); }
    public string TituloEstado => Estado switch
    {
        EstadoVista.Vacio => _todas.Count == 0 ? $"Aún no hay facturas recibidas de este proveedor en {_modulo.Servicios.RazonSocial}" : "Ninguna factura cumple la búsqueda",
        EstadoVista.Error => "No he podido leer las facturas recibidas",
        EstadoVista.Cargando => "Leyendo facturas recibidas…",
        _ => ""
    };
    public string MensajeEstado { get => _mensajeEstado; private set => Fijar(ref _mensajeEstado, value); }
    public string? AccionEstado => Estado == EstadoVista.Error ? "Reintentar" : null;
    public ICommand? ComandoEstado => Estado == EstadoVista.Error ? RefrescarCommand : null;

    public ObservableCollection<OpcionEjerciciosCompraVM> Ejercicios { get; } = [];
    public string Texto { get => _texto; set { if (Fijar(ref _texto, value ?? "")) Filtrar(); } }

    private void Elegir(OpcionEjerciciosCompraVM opcion)
    {
        foreach (var o in Ejercicios.Where(o => !ReferenceEquals(o, opcion))) o.Marcada = false;
        _ejercicios = opcion;
        Filtrar();
    }

    private bool Cumple(FilaCompraTerceroVM f) =>
        f.Contiene(_texto) && (_ejercicios?.Desde is not int desde || f.Datos.Fecha is not { } d || (d.Year >= desde && d.Year <= _ejercicios.Hasta));

    public ObservableCollection<FilaCompraTerceroVM> Filas { get; } = [];

    private void Filtrar()
    {
        Filas.Clear();
        foreach (var f in _todas.Where(Cumple)) Filas.Add(f);
        if (Estado != EstadoVista.Error && Estado != EstadoVista.Cargando || _todas.Count > 0)
            Estado = Filas.Count == 0 ? EstadoVista.Vacio : EstadoVista.Contenido;
        MensajeEstado = _todas.Count == 0 ? "Sus facturas aparecerán aquí al registrarlas en Compras › Facturas de compra." : "Elige otros ejercicios o cambia la búsqueda para ver más facturas.";
        Avisar(nameof(Pie), nameof(TituloEstado), nameof(AccionEstado), nameof(ComandoEstado));
    }

    /// <summary>Selección de la tabla (la mantiene la vista): el ámbito de las acciones del menú contextual.</summary>
    public void CambiarSeleccion(IReadOnlyList<FilaCompraTerceroVM> seleccion)
    {
        _seleccion = seleccion;
        Avisar(nameof(Pie));
        CommandManager.InvalidateRequerySuggested();
    }

    public string Pie
    {
        get
        {
            var texto = $"{Formatos.Plural(Filas.Count, "factura", "facturas")} · base {Formatos.Importe(Filas.Sum(f => f.BaseOrden))} · total {Formatos.Importe(Filas.Sum(f => f.TotalOrden))}";
            return _seleccion.Count > 1
                ? $"{texto} · {_seleccion.Count} seleccionadas: base {Formatos.Importe(_seleccion.Sum(f => f.BaseOrden))} · total {Formatos.Importe(_seleccion.Sum(f => f.TotalOrden))}"
                : texto;
        }
    }

    // ---------- carga ----------

    public async Task CargarAsync()
    {
        if (_todas.Count == 0) Estado = EstadoVista.Cargando;
        try
        {
            var s = _modulo.Servicios;
            var ejercicios = await s.Facturas.EjerciciosAsync(s.Trabajo.IdSociedad);
            var filas = await s.Facturas.ListarDeTerceroAsync(ejercicios, _idsProveedor, _nif);
            var centros = (await s.CentrosCoste.ListarAsync(s.Trabajo.IdSociedad)).ToDictionary(c => c.IdCentroCoste, c => c.Nombre);
            _todas = filas.OrderByDescending(f => f.Fecha ?? DateTime.MaxValue).ThenByDescending(f => f.NumeroFactura, StringComparer.Ordinal)
                .Select(f => new FilaCompraTerceroVM(f, f.IdCentroCoste is int c && centros.TryGetValue(c, out var n) ? n : "")).ToList();
            _aviso = null;
            if (s.Recurrentes is { } recurrentes)
            {
                var faltan = (await recurrentes.PendientesAsync(s.Trabajo.IdSociedad)).Where(p => p.IdTercero == _idTercero && !p.Descartada).OrderBy(p => p.Periodo).ToList();
                if (faltan.Count > 0) _aviso = TextoAviso(faltan);
            }
            Estado = EstadoVista.Contenido;
            Filtrar();
            Resumir(filas);
        }
        catch (Exception ex) when (ex is ProConta.Datos.Persistencia.ExcepcionDatos or InvalidOperationException or IOException)
        {
            Estado = EstadoVista.Error;
            MensajeEstado = ProConta.Datos.Persistencia.ErrorDeExcepcion.Texto(ex, "No he podido leer las compras de este tercero.", "No he podido comunicarme con la base de datos (la red o el servidor no responden) o ha fallado algo inesperado.",
                "Pulsa Actualizar (F5) para volver a intentarlo; si se repite, avisa a quien te da soporte.");
            Avisar(nameof(TituloEstado), nameof(AccionEstado), nameof(ComandoEstado));
        }
        Avisar(nameof(Aviso), nameof(HayAviso));
    }

    private static string TextoAviso(IReadOnlyList<ProConta.Compras.Recurrentes.FacturaRecurrentePendiente> faltan)
    {
        var p = faltan[^1];
        var cada = p.Meses switch { 1 => "cada mes", 2 => "cada dos meses", _ => "cada tres meses" };
        var periodos = string.Join(", ", faltan.Select(f => f.Periodo.ToString("MMMM yyyy", Formatos.Cultura)));
        return $"{(faltan.Count == 1 ? "Falta la factura de" : "Faltan las facturas de")} {periodos}: este proveedor factura {cada} y la última es del " +
               $"{Formatos.Fecha(p.FechaUltima)} ({Formatos.Importe(p.ImporteEstimado)}).";
    }

    /// <summary>Facturas periódicas que faltan (compras/facturas-recurrentes-pendientes); null si no falta ninguna.</summary>
    public string? Aviso => _aviso;
    public bool HayAviso => _aviso is not null;

    // ---------- resumen ----------

    private void Resumir(IReadOnlyList<FilaFacturaCompra> filas)
    {
        var t = _modulo.Servicios.Trabajo.Ejercicio;
        var r = _resumen = ResumenComprasTercero.Calcular(filas, t, DateTime.Today);
        var meses = new[] { "ene", "feb", "mar", "abr", "may", "jun", "jul", "ago", "sep", "oct", "nov", "dic" };
        _grafico = new DatosGrafico(meses,
            [new SerieGrafico(t.ToString(Formatos.Cultura), PaletaGraficos.Serie1, r.PorMes.Select(v => (decimal?)v).ToList()),
             new SerieGrafico((t - 1).ToString(Formatos.Cultura), PaletaGraficos.Serie2, r.PorMesAnterior.Select(v => (decimal?)v).ToList())],
            i => new ContenidoTooltip(meses[i],
            [
                new FilaTooltip(t.ToString(Formatos.Cultura), Formatos.Importe(r.PorMes[i]), PaletaGraficos.Serie1),
                new FilaTooltip((t - 1).ToString(Formatos.Cultura), Formatos.Importe(r.PorMesAnterior[i]), PaletaGraficos.Serie2),
            ]), Descripcion: $"Base recibida por mes en {t} frente a {t - 1}");
        Avisar(nameof(TituloGasto), nameof(Gasto), nameof(Comparacion), nameof(TituloIva), nameof(Iva), nameof(MediaMensual), nameof(DetalleMedia),
            nameof(SinContabilizar), nameof(Grafico), nameof(LeyendaActual), nameof(LeyendaAnterior));
    }

    public string TituloGasto => $"Gasto en {_modulo.Servicios.Trabajo.Ejercicio} (base)";
    public string Gasto => _resumen is null ? "" : Formatos.Importe(_resumen.Gasto);
    public string Comparacion
    {
        get
        {
            if (_resumen is not { } r) return "";
            var periodo = r.Corte is { } c ? $"01/01–{c:dd/MM}/{r.Ejercicio - 1}" : (r.Ejercicio - 1).ToString(Formatos.Cultura);
            return r.Variacion is { } v ? $"{(v >= 0 ? "▲" : "▼")} {Math.Abs(v).ToString("0.0", Formatos.Cultura)} % frente a {periodo}" : $"Sin facturas en {periodo}";
        }
    }
    public string TituloIva => $"IVA soportado en {_modulo.Servicios.Trabajo.Ejercicio}";
    public string Iva => _resumen is null ? "" : Formatos.Importe(_resumen.Iva);
    public string MediaMensual => _resumen is null ? "" : Formatos.Importe(_resumen.MediaMensual);
    public string DetalleMedia => _resumen is null ? "" : _resumen.Centros switch { 0 => "Sin centro de coste", 1 => "1 centro de coste", var n => $"{n} centros de coste" };
    public string SinContabilizar => (_resumen?.SinContabilizar ?? 0).ToString(Formatos.Cultura);
    public DatosGrafico? Grafico => _grafico;
    public string LeyendaActual => _modulo.Servicios.Trabajo.Ejercicio.ToString(Formatos.Cultura);
    public string LeyendaAnterior => (_modulo.Servicios.Trabajo.Ejercicio - 1).ToString(Formatos.Cultura);

    // ---------- acciones ----------

    public ICommand AbrirCommand { get; }
    public ICommand AbrirPdfCommand { get; }
    public ICommand AbrirCarpetaCommand { get; }
    public ICommand CopiarRutaCommand { get; }
    public ICommand RefrescarCommand { get; }
    public ICommand VerEnRecibidasCommand { get; }
    public ICommand VerRecurrentesCommand { get; }
}
