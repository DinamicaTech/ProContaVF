using System.Collections.ObjectModel;
using System.Windows.Input;
using ProConta.Facturacion.Facturas;
using ProConta.Facturacion.Programadas;
using ProConta.UI.Base.Comandos;
using ProConta.UI.Base.Formato;
using ProConta.UI.Base.Graficos;
using ProConta.UI.Base.Modelos;

namespace ProConta.Facturacion.UI.VistaModelos;

/// <summary>Facturas de un cliente para la lista de la pestaña Ventas de su ficha: cómo se leen y a quién se avisa al leerlas.</summary>
internal sealed class FuenteVentasTercero(int? idCliente, Func<Task<(IReadOnlyList<FilaFactura> Facturas, IReadOnlyDictionary<int, SituacionCobro> Cobros)>> leer)
{
    public int? IdCliente { get; } = idCliente;
    public Func<Task<(IReadOnlyList<FilaFactura> Facturas, IReadOnlyDictionary<int, SituacionCobro> Cobros)>> LeerAsync { get; } = leer;

    /// <summary>Se llama después de cada lectura (la pestaña rehace su resumen).</summary>
    public Action? Leidas { get; set; }
}

/// <summary>Programadas de un cliente para la pestaña Ventas de su ficha.</summary>
internal sealed class FuenteProgramadasTercero(int? idCliente, Func<Task<IReadOnlyDictionary<int, int>>> generadas, Action<int> verFacturas)
{
    public int? IdCliente { get; } = idCliente;

    /// <summary>Facturas generadas por cada programada, en todos los ejercicios.</summary>
    public Func<Task<IReadOnlyDictionary<int, int>>> GeneradasAsync { get; } = generadas;

    /// <summary>«Ver sus facturas»: filtra la lista de facturas de la misma pestaña.</summary>
    public Action<int> VerFacturas { get; } = verFacturas;
}

/// <summary>Opción del selector de ejercicios de la pestaña (el de trabajo y el anterior, uno de ellos o todos).</summary>
public sealed class OpcionEjerciciosVM(string texto, string ayuda, int? desde, int? hasta, Action<OpcionEjerciciosVM> elegir) : ModeloVista
{
    private bool _marcada;
    public string Texto { get; } = texto;
    public string Ayuda { get; } = ayuda;
    public int? Desde { get; } = desde;
    public int? Hasta { get; } = hasta;
    public bool Marcada { get => _marcada; set { if (Fijar(ref _marcada, value) && value) elegir(this); } }
}

/// <summary>
/// Pestaña Ventas de la ficha de un tercero cliente (terceros/pantallas 2026-12-01, RF-TER-15): arriba sus facturas programadas
/// y abajo sus facturas emitidas en la sociedad de trabajo, con un resumen y la base facturada por mes del ejercicio de trabajo
/// frente al anterior. Elegir una programada deja abajo solo las facturas que ha generado; quitar la selección vuelve a todas.
/// Las dos listas son las de Facturas y Facturas programadas (mismas columnas y acciones), filtradas por el cliente.
/// </summary>
public sealed class VentasTerceroVM : ModeloVista
{
    private readonly ModuloFacturacion _modulo;
    private readonly string _nombre;
    private readonly int _idCliente;
    private IReadOnlyList<FilaFactura> _facturas = [];
    private IReadOnlyDictionary<int, SituacionCobro> _cobros = new Dictionary<int, SituacionCobro>();
    private IReadOnlyList<FacturaProgramada> _programadasCliente = [];
    private ResumenVentasTercero? _resumen;
    private DatosGrafico? _grafico;

    private VentasTerceroVM(ModuloFacturacion modulo, int idCliente, string nombre)
    {
        _modulo = modulo;
        _idCliente = idCliente;
        _nombre = nombre;
        var s = modulo.Servicios;
        Facturas = new ListadoFacturasVM(modulo, new FuenteVentasTercero(idCliente, LeerFacturasAsync) { Leidas = Resumir });
        Programadas = new ListadoProgramadasVM(modulo, new FuenteProgramadasTercero(idCliente, GeneradasAsync, id => Facturas.FiltrarPorProgramada(id)));
        Programadas.SeleccionCambiada += sel => Facturas.FiltrarPorProgramada(sel.Count == 1 ? sel[0].Id : null);
        VerEnFacturasCommand = new ComandoDelegado(() => _ = _modulo.VerFacturasDeClienteAsync(_idCliente, _nombre));
        var t = s.Trabajo.Ejercicio;
        Ejercicios.Add(new OpcionEjerciciosVM($"{t - 1} y {t}", $"Facturas de {t - 1} y {t}", t - 1, t, Elegir));
        Ejercicios.Add(new OpcionEjerciciosVM($"{t}", $"Facturas de {t}", t, t, Elegir));
        Ejercicios.Add(new OpcionEjerciciosVM($"{t - 1}", $"Facturas de {t - 1}", t - 1, t - 1, Elegir));
        Ejercicios.Add(new OpcionEjerciciosVM("Todos", "Todas las facturas del cliente en la sociedad, de todos los ejercicios", null, null, Elegir));
        Ejercicios[0].Marcada = true;
    }

    public ListadoFacturasVM Facturas { get; }
    public ListadoProgramadasVM Programadas { get; }
    public ObservableCollection<OpcionEjerciciosVM> Ejercicios { get; } = [];
    public ICommand VerEnFacturasCommand { get; }
    public ICommand NuevaFacturaCommand => Facturas.NuevaCommand;
    public ICommand NuevaProgramadaCommand => Programadas.NuevaCommand;

    private void Elegir(OpcionEjerciciosVM opcion)
    {
        foreach (var o in Ejercicios.Where(o => !ReferenceEquals(o, opcion))) o.Marcada = false;
        // Los borradores aún sin fecha se ven siempre: son trabajo pendiente.
        Facturas.FiltrarPorPeriodo(opcion.Desde is null ? null
            : f => f.FechaFactura is not { } d || (d.Year >= opcion.Desde && d.Year <= opcion.Hasta));
    }

    // ---------- carga ----------

    /// <summary>
    /// Crea la pestaña para el tercero y lee sus programadas y sus facturas; null si el tercero no es cliente (la ficha lo explica
    /// con un aviso y el acceso a Roles).
    /// </summary>
    internal static async Task<VentasTerceroVM?> CrearAsync(ModuloFacturacion modulo, int idTercero, string nombre)
    {
        if (await modulo.Servicios.Consulta.ClienteDeTerceroAsync(idTercero) is not int idCliente) return null;
        var vm = new VentasTerceroVM(modulo, idCliente, nombre);
        await vm.RecargarAsync();
        return vm;
    }

    /// <summary>Vuelve a leer las dos listas (otra pantalla ha cambiado una factura o una programada).</summary>
    public async Task RecargarAsync()
    {
        await Programadas.CargarAsync();
        await Facturas.CargarAsync();
        CommandManager.InvalidateRequerySuggested();
    }

    private async Task<(IReadOnlyList<FilaFactura> Facturas, IReadOnlyDictionary<int, SituacionCobro> Cobros)> LeerFacturasAsync()
    {
        var c = _idCliente;
        var s = _modulo.Servicios;
        var facturas = await s.Consulta.ListarDeClienteAsync(s.Trabajo.IdSociedad, c);
        var cobros = await s.Consulta.CobrosDeClienteAsync(c);
        _programadasCliente = (await s.Programadas.ListarAsync(s.Trabajo.IdSociedad)).Where(p => p.Plantilla.IdCliente == c).ToList();
        _facturas = facturas;
        _cobros = cobros;
        return (facturas, cobros);
    }

    private async Task<IReadOnlyDictionary<int, int>> GeneradasAsync()
    {
        var c = _idCliente;
        var s = _modulo.Servicios;
        var facturas = await s.Consulta.ListarDeClienteAsync(s.Trabajo.IdSociedad, c);
        return facturas.Where(f => f.IdFacturaProgramada is not null).GroupBy(f => f.IdFacturaProgramada!.Value).ToDictionary(g => g.Key, g => g.Count());
    }

    // ---------- resumen ----------

    private void Resumir()
    {
        var t = _modulo.Servicios.Trabajo.Ejercicio;
        _resumen = ResumenVentasTercero.Calcular(_facturas, _cobros, t, DateTime.Today);
        var meses = new[] { "ene", "feb", "mar", "abr", "may", "jun", "jul", "ago", "sep", "oct", "nov", "dic" };
        var r = _resumen;
        _grafico = new DatosGrafico(meses,
            [new SerieGrafico(t.ToString(Formatos.Cultura), PaletaGraficos.Serie1, r.PorMes.Select(v => (decimal?)v).ToList()),
             new SerieGrafico((t - 1).ToString(Formatos.Cultura), PaletaGraficos.Serie2, r.PorMesAnterior.Select(v => (decimal?)v).ToList())],
            i => new ContenidoTooltip(meses[i],
            [
                new FilaTooltip(t.ToString(Formatos.Cultura), Formatos.Importe(r.PorMes[i]), PaletaGraficos.Serie1),
                new FilaTooltip((t - 1).ToString(Formatos.Cultura), Formatos.Importe(r.PorMesAnterior[i]), PaletaGraficos.Serie2),
            ]), Descripcion: $"Base facturada por mes en {t} frente a {t - 1}");
        Avisar(nameof(TituloFacturado), nameof(Facturado), nameof(Comparacion), nameof(ComparacionSube), nameof(PendienteCobro), nameof(DetallePendiente),
            nameof(ProgramadasActivas), nameof(DetalleProgramadas), nameof(Borradores), nameof(Grafico), nameof(LeyendaActual), nameof(LeyendaAnterior));
    }

    public string TituloFacturado => $"Facturado en {_modulo.Servicios.Trabajo.Ejercicio} (base)";
    public string Facturado => _resumen is null ? "" : Formatos.Importe(_resumen.Facturado);

    /// <summary>«▲ 2,2 % frente a 01/01–01/12/2025», o lo facturado en el anterior si allí no hubo nada.</summary>
    public string Comparacion
    {
        get
        {
            if (_resumen is not { } r) return "";
            var periodo = r.Corte is { } c ? $"01/01–{c:dd/MM}/{r.Ejercicio - 1}" : (r.Ejercicio - 1).ToString(Formatos.Cultura);
            return r.Variacion is { } v ? $"{(v >= 0 ? "▲" : "▼")} {Math.Abs(v).ToString("0.0", Formatos.Cultura)} % frente a {periodo}" : $"Sin facturas en {periodo}";
        }
    }

    public bool ComparacionSube => _resumen?.Variacion is >= 0;
    public string PendienteCobro => _resumen is null ? "" : Formatos.Importe(_resumen.PendienteCobro);
    public string DetallePendiente => _resumen is not { } r ? "" : r.Pendientes + r.Devueltas == 0 ? "Todo cobrado o sin conciliar aún"
        : Formatos.Plural(r.Pendientes + r.Devueltas, "factura", "facturas") + (r.Devueltas > 0 ? $" · {Formatos.Plural(r.Devueltas, "devuelta", "devueltas")}" : "");
    public string ProgramadasActivas => _programadasCliente.Count(p => p.Activa && !p.Finalizada).ToString(Formatos.Cultura);
    public string DetalleProgramadas
    {
        get
        {
            var proxima = _programadasCliente.Where(p => p.Activa && !p.Finalizada && p.ProximaCalculada is not null).OrderBy(p => p.ProximaCalculada).FirstOrDefault();
            return proxima is null ? "Ninguna pendiente de generar"
                : $"Próxima {Formatos.Fecha(proxima.ProximaCalculada!.Value)} · {Formatos.Importe(proxima.Plantilla.Totales.ImporteTotal.Valor)}";
        }
    }
    public string Borradores => (_resumen?.Borradores ?? 0).ToString(Formatos.Cultura);
    public DatosGrafico? Grafico => _grafico;
    public string LeyendaActual => _modulo.Servicios.Trabajo.Ejercicio.ToString(Formatos.Cultura);
    public string LeyendaAnterior => (_modulo.Servicios.Trabajo.Ejercicio - 1).ToString(Formatos.Cultura);
}
