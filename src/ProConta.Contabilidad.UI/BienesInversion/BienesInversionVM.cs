using System.Collections.ObjectModel;
using System.Windows.Input;
using ProConta.Contabilidad.Iva;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;
using ProConta.UI.Base.Comandos;
using ProConta.UI.Base.Contenedor;
using ProConta.UI.Base.Controles;
using ProConta.UI.Base.Formato;
using ProConta.UI.Base.Modelos;

namespace ProConta.Contabilidad.UI.BienesInversion;

/// <summary>Contexto de la pantalla Bienes de inversión y lo que abre fuera de ella.</summary>
public sealed record ContextoBienesInversion(ServicioBienesInversion Servicio, ContextoSociedadEjercicio Trabajo, string RazonSocial, Actor Actor, Action<string> Avisar)
{
    /// <summary>Muestra un asiento (el de la compra o el de la regularización).</summary>
    public Func<int, Task>? VerAsiento { get; init; }
    /// <summary>Abre la ficha de un activo.</summary>
    public Action<int>? AbrirActivo { get; init; }
    /// <summary>Abre Contabilidad › Prorrata de IVA, donde se fija la definitiva.</summary>
    public Action? AbrirProrrata { get; init; }
}

/// <summary>Diálogos de la pantalla (para poder probar el VM sin ventanas).</summary>
public interface IDialogosBienesInversion : IDialogosBase
{
    string? PedirMotivo(string titulo, string explicacion);
    void Error(string titulo, string mensaje);
    /// <summary>«Revisar compras del grupo 2…»: el operador decide, compra a compra, si pasa al libro y cómo. Null: cancelado.</summary>
    IReadOnlyList<CandidataBienInversion>? RevisarCompras(IReadOnlyList<CandidataBienInversion> candidatas, int ejercicio);
    /// <summary>Pide el % inicial (prorrata del año de compra) de un bien. Null: cancelado.</summary>
    decimal? PedirPorcentaje(string titulo, string explicacion, decimal actual);
    /// <summary>Elige un activo de la sociedad. Null: cancelado; 0: quitar el activo.</summary>
    int? ElegirActivo(IReadOnlyList<ActivoBienInversion> activos, int? actual);
}

/// <summary>Fila del libro.</summary>
public sealed class FilaBienInversionVM(RegularizacionBien r, string? activo, decimal? regularizadoAntes) : ModeloVista
{
    public RegularizacionBien Datos { get; } = r;
    public BienInversion Bien => Datos.Bien;
    public int Id => Bien.Id;
    public DateTime Fecha => Bien.FechaCompra;
    public string FechaTexto => Formatos.Fecha(Bien.FechaCompra);
    public string Descripcion => Bien.Descripcion;
    public string Origen => string.Join(" · ", new[] { Bien.Proveedor, Bien.NumeroFactura, Bien.Cuenta }.Where(x => !string.IsNullOrWhiteSpace(x)));
    public string Activo => activo ?? "";
    public string Tipo => Bien.EsInmueble ? "Inmueble · 10 años" : "Bien · 5 años";
    public decimal Base => Bien.Base;
    public decimal Cuota => Bien.Cuota;
    public string BaseTexto => Formatos.Importe(Bien.Base);
    public string CuotaTexto => Formatos.Importe(Bien.Cuota);
    public string Inicial => Bien.EsBienInversion ? Porcentaje(Bien.PorcentajeInicial) : "—";
    public string Deducido => Bien.EsBienInversion ? Formatos.Importe(Bien.Deducido) : "—";
    public string Ano => Datos.EnPeriodo ? $"{Datos.AnoDelPeriodo} de {Bien.Anos}" : "—";
    public string PorcentajeAno => Datos.EnPeriodo && Datos.Definitiva is decimal d ? Porcentaje(d) : "—";
    public string Puntos => Datos.Puntos is decimal p && Datos.Estado is EstadoBienInversion.SinRegularizar or EstadoBienInversion.Regulariza ? (p > 0 ? "+" : "") + p.ToString("0.##", Formatos.Cultura) : "—";
    public decimal Importe => Datos.Importe;
    public string ImporteTexto => Datos.Estado == EstadoBienInversion.Regulariza ? Formatos.Importe(Datos.Importe) : Datos.EnPeriodo ? "0,00 €" : "—";
    public decimal RegularizadoAntes => regularizadoAntes ?? 0m;

    public string Estado => Datos.Estado switch
    {
        EstadoBienInversion.NoEsBien => "No es bien de inversión",
        EstadoBienInversion.FueraDePeriodo => "Periodo terminado",
        EstadoBienInversion.AnoDeCompra => "Año de compra",
        EstadoBienInversion.SinDefinitiva => "Falta la definitiva",
        EstadoBienInversion.Regulariza => Datos.Importe > 0m ? "Regulariza a favor" : "Regulariza en contra",
        _ => $"Sin regularizar · {Math.Abs(Datos.Puntos ?? 0m).ToString("0.##", Formatos.Cultura)} puntos",
    };

    /// <summary>Clase para el color de la pastilla: OK, AVISO, INFO o NADA.</summary>
    public string ClaseEstado => Datos.Estado switch
    {
        EstadoBienInversion.Regulariza => "INFO",
        EstadoBienInversion.SinDefinitiva => "AVISO",
        EstadoBienInversion.SinRegularizar or EstadoBienInversion.AnoDeCompra => "OK",
        _ => "NADA",
    };

    public string AyudaEstado => Datos.Estado switch
    {
        EstadoBienInversion.NoEsBien => Bien.Motivo ?? "Marcada como «no es bien de inversión»: no se regulariza.",
        EstadoBienInversion.FueraDePeriodo => $"Su periodo de regularización fue de {Bien.AnoInicioUso} a {Bien.UltimoAno}: ya no se regulariza.",
        EstadoBienInversion.AnoDeCompra => "Este año se dedujo con su prorrata: la regularización empieza el año que viene.",
        EstadoBienInversion.SinDefinitiva => "El ejercicio no tiene la prorrata definitiva fijada: fíjala en Prorrata de IVA.",
        EstadoBienInversion.Regulariza => $"La definitiva se aparta más de 10 puntos del {Inicial} del año de compra: (IVA × % del año − deducido) / {Bien.Anos}.",
        _ => "La definitiva se aparta 10 puntos o menos del % del año de compra: no se regulariza.",
    };

    public bool EsBien => Bien.EsBienInversion;

    private static string Porcentaje(decimal v) => v.ToString("0.##", Formatos.Cultura) + " %";
}

/// <summary>Fila del detalle por años de un bien.</summary>
public sealed record FilaAnoBienVM(string Ano, string Porcentaje, string Puntos, string Importe, string Estado, bool EsActual);

/// <summary>Línea del asiento propuesto.</summary>
public sealed record FilaLineaBienesVM(string Cuenta, string Centro, string Concepto, string Debe, string Haber);

/// <summary>
/// Pantalla Contabilidad › Procesos contables › Fin de ejercicio › Bienes de inversión (contabilidad/procesos/regularizacion-bienes-inversion,
/// maqueta v2 validada el 2026-11-30): el libro registro de bienes de inversión con la regularización de cada bien en el ejercicio de
/// trabajo, el detalle por años del bien elegido y el asiento del 31/12, que se graba aquí («Grabar el asiento…») con la prorrata definitiva
/// del año ya fijada. Las acciones sobre los bienes van en el menú contextual; «Revisar compras del grupo 2…» y Actualizar, en la cabecera.
/// </summary>
public sealed class BienesInversionVM : ModeloVista, IPestanaTrabajo
{
    private readonly ContextoBienesInversion _ctx;
    private readonly IDialogosBienesInversion _dialogos;
    private readonly Action? _alCerrar;
    private object? _vista;
    private bool _ocupado;
    private EstadoVista _estado = EstadoVista.Cargando;
    private string _mensajeEstado = "";
    private LibroBienesInversion? _libro;
    private string _filtro = "periodo";
    private string _busqueda = "";
    private int _sinRevisar;
    private IReadOnlyList<FilaBienInversionVM> _todas = [];
    private IReadOnlyList<FilaBienInversionVM> _seleccion = [];

    public BienesInversionVM(ContextoBienesInversion ctx, IDialogosBienesInversion dialogos, Action? alCerrar = null)
    {
        _ctx = ctx;
        _dialogos = dialogos;
        _alCerrar = alCerrar;
        RefrescarCommand = new ComandoDelegado(() => _ = CargarAsync());
        RevisarCommand = new ComandoDelegado(() => _ = RevisarAsync(), () => !_ocupado && _libro is not null);
        GrabarCommand = new ComandoDelegado(() => _ = GrabarAsync(), () => !_ocupado && PorQueNoGrabar is null);
        DeshacerCommand = new ComandoDelegado(() => _ = DeshacerAsync(), () => !_ocupado && _libro?.IdAsiento is not null);
        VerAsientoCommand = new ComandoDelegado(() => _ = VerAsync(_libro?.IdAsiento), () => _libro?.IdAsiento is not null && _ctx.VerAsiento is not null);
        ProrrataCommand = new ComandoDelegado(() => _ctx.AbrirProrrata?.Invoke(), () => _ctx.AbrirProrrata is not null);
        FiltroCommand = new ComandoDelegado(f => { _filtro = f as string ?? "periodo"; Avisar(nameof(Filtro)); Filtrar(); });
        VerCompraCommand = new ComandoDelegado(() => _ = VerAsync(Una?.Bien.IdAsientoCompra), () => Una?.Bien.IdAsientoCompra is not null && _ctx.VerAsiento is not null);
        AbrirActivoCommand = new ComandoDelegado(() => _ctx.AbrirActivo?.Invoke(Una!.Bien.IdActivo!.Value), () => Una?.Bien.IdActivo is not null && _ctx.AbrirActivo is not null);
        AsociarActivoCommand = new ComandoDelegado(() => _ = AsociarActivoAsync(), () => !_ocupado && Una is not null);
        PorcentajeCommand = new ComandoDelegado(() => _ = CambiarPorcentajeAsync(), () => !_ocupado && Una is { EsBien: true });
        InmuebleCommand = new ComandoDelegado(() => _ = CambiarAsync(Una!, new CambioBienInversion(EsInmueble: !Una!.Bien.EsInmueble), Una!.Bien.EsInmueble ? "Ya no es un inmueble: 5 años." : "Es un inmueble: 10 años."),
            () => !_ocupado && Una is { EsBien: true });
        NoEsBienCommand = new ComandoDelegado(() => _ = NoEsBienAsync(), () => !_ocupado && _seleccion.Count > 0 && _seleccion.All(f => f.EsBien));
        EsBienCommand = new ComandoDelegado(() => _ = EsBienAsync(), () => !_ocupado && _seleccion.Count > 0 && _seleccion.All(f => !f.EsBien));
        VentaCommand = new ComandoDelegado(() => { }, () => false);
    }

    // ---------- pestaña ----------
    public string Titulo => "Bienes de inversión";
    public string Ayuda => $"Libro registro de bienes de inversión y regularización de su IVA por la prorrata de {_ctx.RazonSocial} · {_ctx.Trabajo.Ejercicio}";
    public string Icono => "building";
    public bool TieneCambios => false;
    public bool GuardadoFallido => false;
    public object Vista => _vista ??= new PantallaBienesInversion { DataContext = this };
    public IReadOnlyList<string> DescribirCambios() => [];
    public Task<bool> GuardarAsync() => Task.FromResult(true);
    public void Descartar() { }
    public void AlCerrar() => _alCerrar?.Invoke();

    // ---------- comandos ----------
    public ICommand RefrescarCommand { get; }
    public ICommand RevisarCommand { get; }
    public ICommand GrabarCommand { get; }
    public ICommand DeshacerCommand { get; }
    public ICommand VerAsientoCommand { get; }
    public ICommand ProrrataCommand { get; }
    public ICommand FiltroCommand { get; }
    public ICommand VerCompraCommand { get; }
    public ICommand AbrirActivoCommand { get; }
    public ICommand AsociarActivoCommand { get; }
    public ICommand PorcentajeCommand { get; }
    public ICommand InmuebleCommand { get; }
    public ICommand NoEsBienCommand { get; }
    public ICommand EsBienCommand { get; }
    public ICommand VentaCommand { get; }

    // ---------- estado ----------
    public string Subtitulo => $"Libro registro y regularización por la prorrata · {_ctx.RazonSocial} · {_ctx.Trabajo.Ejercicio}";
    public EstadoVista Estado { get => _estado; private set => Fijar(ref _estado, value); }
    public string MensajeEstado { get => _mensajeEstado; private set => Fijar(ref _mensajeEstado, value); }
    public bool Ocupado { get => _ocupado; private set { if (Fijar(ref _ocupado, value)) CommandManager.InvalidateRequerySuggested(); } }
    public string Filtro => _filtro;
    public string Busqueda { get => _busqueda; set { if (Fijar(ref _busqueda, value)) Filtrar(); } }

    public ObservableCollection<FilaBienInversionVM> Filas { get; } = [];
    public string Recuento => Formatos.Plural(Filas.Count, "compra", "compras");

    // ---------- resumen ----------
    public string Definitiva => _libro?.Definitiva is decimal d ? d.ToString("0.##", Formatos.Cultura) + " %" : "—";
    public string AyudaDefinitiva => _libro?.Definitiva is null ? "Sin fijar: se fija en Prorrata de IVA" : "Fijada en Prorrata de IVA";
    public string EnPeriodo => Formatos.Recuento(_todas.Count(f => f.EsBien && f.Datos.EnPeriodo));
    public string Casilla43 => _libro is not { Definitiva: not null } l ? "—" : Formatos.Importe(l.Calculada);
    public string AyudaCasilla43 => _libro switch
    {
        null => "",
        { Definitiva: null } => "Se calcula cuando fijes la definitiva",
        { Calculada: 0m } => "Ningún bien se aparta más de 10 puntos",
        { Calculada: > 0m } => "A favor de la sociedad",
        _ => "En contra de la sociedad",
    };
    public string SinRevisar => Formatos.Recuento(_sinRevisar);
    public string AyudaSinRevisar => _sinRevisar == 0 ? "Todas las compras del grupo 2 con IVA en prorrata están en el libro" : "Compras del grupo 2 con IVA en prorrata que aún no están en el libro: «Revisar compras del grupo 2…»";

    // ---------- selección y detalle ----------
    public IReadOnlyList<FilaBienInversionVM> Seleccion
    {
        get => _seleccion;
        set { _seleccion = value ?? []; Avisar(nameof(Seleccion), nameof(Detalle), nameof(HayDetalle), nameof(TituloDetalle), nameof(SubtituloDetalle), nameof(TextoSinDetalle), nameof(FormulaDetalle), nameof(MotivoDetalle), nameof(HayMotivo)); CommandManager.InvalidateRequerySuggested(); }
    }

    private FilaBienInversionVM? Una => _seleccion.Count == 1 ? _seleccion[0] : null;
    public bool HayDetalle => Una is { EsBien: true };
    public bool HayMotivo => Una is { EsBien: false };
    public string MotivoDetalle => Una?.Bien.Motivo ?? "";
    public string TextoSinDetalle => _seleccion.Count > 1 ? "Elige un solo bien para ver su detalle." : "Elige un bien del libro para ver su detalle.";
    public string TituloDetalle => Una?.Descripcion ?? "";
    public string SubtituloDetalle => Una is { } f ? $"{f.Tipo} · {f.Bien.AnoInicioUso}–{f.Bien.UltimoAno} · {f.Origen} · IVA {f.CuotaTexto}, deducido {f.Deducido} al {f.Inicial}" : "";
    public string FormulaDetalle => Una is { } f
        ? $"Cada año: (IVA × % del año − deducido) / {f.Bien.Anos}, solo si se aparta más de 10 puntos = ({f.CuotaTexto} × % − {f.Deducido}) / {f.Bien.Anos}"
        : "";

    public IReadOnlyList<FilaAnoBienVM> Detalle
    {
        get
        {
            if (Una is not { EsBien: true } f || _libro is null) return [];
            var r = new List<FilaAnoBienVM>();
            for (var ano = f.Bien.AnoInicioUso; ano <= f.Bien.UltimoAno; ano++)
            {
                decimal? pct = ano == _libro.Ejercicio ? _libro.Definitiva : _libro.Prorratas.TryGetValue(ano, out var p) ? p : null;
                var calc = CalculoBienesInversion.Calcular(f.Bien, ano, pct);
                decimal? grabado = _libro.Regularizado.TryGetValue(f.Id, out var porAno) && porAno.TryGetValue(ano, out var g) ? g : null;
                var estado = calc.Estado switch
                {
                    EstadoBienInversion.AnoDeCompra => $"Año de compra · se deduce el {f.Inicial}",
                    EstadoBienInversion.SinDefinitiva => ano > _libro.Ejercicio ? "Por venir" : "Sin la definitiva",
                    EstadoBienInversion.Regulariza when grabado is not null => "Regularizada",
                    EstadoBienInversion.Regulariza when ano == _libro.Ejercicio => "Se regulariza este año",
                    EstadoBienInversion.Regulariza => "Pasaba de 10 puntos (no grabada en el programa)",
                    _ => "Sin regularizar",
                };
                r.Add(new FilaAnoBienVM(ano.ToString(Formatos.Cultura), pct is decimal x ? x.ToString("0.##", Formatos.Cultura) + " %" : "—",
                    calc.Puntos is decimal pt && calc.Estado != EstadoBienInversion.AnoDeCompra ? (pt > 0 ? "+" : "") + pt.ToString("0.##", Formatos.Cultura) : "—",
                    grabado is decimal gr ? Formatos.Importe(gr) : calc.Estado == EstadoBienInversion.Regulariza ? Formatos.Importe(calc.Importe) : "—",
                    estado, ano == _libro.Ejercicio));
            }
            return r;
        }
    }

    // ---------- asiento ----------
    public IReadOnlyList<FilaLineaBienesVM> Lineas => _libro?.Lineas.Select(l => new FilaLineaBienesVM(l.Cuenta, l.NombreCentro ?? "", l.Concepto,
        Formatos.ImporteOVacio(l.Debe), Formatos.ImporteOVacio(l.Haber))).ToList() ?? [];
    public bool HayLineas => _libro is { Lineas.Count: > 0 };
    public string TotalDebe => _libro is null ? "" : Formatos.Importe(_libro.TotalDebe);
    public string TotalHaber => _libro is null ? "" : Formatos.Importe(_libro.TotalHaber);
    public string TituloAsiento => $"Asiento del 31/12/{_ctx.Trabajo.Ejercicio}";
    public bool SinDefinitiva => _libro is { Definitiva: null };
    public bool Grabado => _libro?.IdAsiento is not null;

    public string EstadoAsiento => _libro switch
    {
        null => "",
        { Definitiva: null } => $"La prorrata definitiva de {_ctx.Trabajo.Ejercicio} aún no está fijada. Cuando la fijes en Prorrata de IVA, la regularización de los bienes se calcula con ella.",
        { Lineas.Count: 0, IdAsiento: null } => $"En {_ctx.Trabajo.Ejercicio} no hay asiento: ningún bien en periodo se aparta más de 10 puntos de su % del año de compra. La casilla 43 del 303 del 4T va a 0,00.",
        { Lineas.Count: 0 } => "Ya no hay nada que regularizar, pero queda el asiento de antes: grábalo de nuevo para borrarlo.",
        { AlDia: true } l => $"Grabado (asiento {l.IdAsiento}). Va a la casilla 43 del 303 del 4T ({Formatos.Importe(l.Calculada)}) y a la 63 del 390. La liquidación del 4T salda la 4729.",
        { IdAsiento: not null } l => $"Desactualizado: el asiento tiene {Formatos.Importe(l.Grabada)} y ahora se calcula {Formatos.Importe(l.Calculada)}. Vuelve a grabarlo.",
        var l => $"Propuesta, aún no grabada: {Formatos.Importe(l.Calculada)} {(l.Calculada > 0m ? "a favor" : "en contra")}, a la casilla 43 del 303 del 4T. Si después cambias la definitiva en Prorrata de IVA, este asiento se vuelve a calcular.",
    };

    public string ClaseAsiento => _libro switch
    {
        null or { Definitiva: null } => "AVISO",
        { AlDia: true } => "OK",
        { IdAsiento: not null } => "AVISO",
        _ => "INFO",
    };

    public string TextoGrabar => Grabado ? "Volver a grabar el asiento…" : "Grabar el asiento…";

    public string? PorQueNoGrabar => _libro switch
    {
        null => "Espera a que se calcule el libro.",
        { Definitiva: null } => "Falta la prorrata definitiva del ejercicio: fíjala en Prorrata de IVA.",
        { AlDia: true } => "El asiento ya coincide con lo que se calcula: no hay nada que grabar.",
        _ => null,
    };

    // ---------- carga ----------
    public async Task CargarAsync()
    {
        try
        {
            if (_libro is null) Estado = EstadoVista.Cargando;
            if (!await _ctx.Servicio.DisponibleAsync())
            {
                Estado = EstadoVista.Error;
                MensajeEstado = "La BD aún no tiene el libro de bienes de inversión (esquema 91). Actualiza la BD con el programa nuevo y vuelve a abrir la pantalla.";
                return;
            }
            var libro = await _ctx.Servicio.LibroAsync(_ctx.Trabajo);
            var idSel = _seleccion.Select(s => s.Id).ToHashSet();
            _libro = libro;
            _todas = libro.Bienes.Select(r => new FilaBienInversionVM(r, r.Bien.IdActivo is int a && libro.Activos.TryGetValue(a, out var n) ? n : null,
                libro.Regularizado.TryGetValue(r.Bien.Id, out var porAno) ? porAno.Values.Sum() : null)).ToList();
            Estado = EstadoVista.Contenido;
            Filtrar(idSel);
            Avisar(nameof(Definitiva), nameof(AyudaDefinitiva), nameof(EnPeriodo), nameof(Casilla43), nameof(AyudaCasilla43), nameof(Lineas), nameof(HayLineas), nameof(TotalDebe),
                nameof(TotalHaber), nameof(SinDefinitiva), nameof(Grabado), nameof(EstadoAsiento), nameof(ClaseAsiento), nameof(TextoGrabar), nameof(PorQueNoGrabar), nameof(Detalle));
            CommandManager.InvalidateRequerySuggested();
            _sinRevisar = (await _ctx.Servicio.CandidatasAsync(_ctx.Trabajo)).Count;
            Avisar(nameof(SinRevisar), nameof(AyudaSinRevisar));
        }
        catch (Exception ex)
        {
            Estado = EstadoVista.Error;
            MensajeEstado = FallosLectura.Leer(ex, "leer el libro de bienes de inversión");
        }
    }

    private void Filtrar(IReadOnlySet<int>? mantener = null)
    {
        var texto = _busqueda.Trim();
        var filas = _todas.Where(f => _filtro switch
        {
            "periodo" => f.EsBien && f.Datos.EnPeriodo,
            "fuera" => f.EsBien && !f.Datos.EnPeriodo,
            "no" => !f.EsBien,
            _ => true,
        }).Where(f => texto.Length == 0 || $"{f.Descripcion} {f.Origen} {f.Activo}".Contains(texto, StringComparison.CurrentCultureIgnoreCase)).ToList();
        Filas.Clear();
        foreach (var f in filas) Filas.Add(f);
        Avisar(nameof(Recuento));
        var keep = mantener ?? _seleccion.Select(s => s.Id).ToHashSet();
        Seleccion = filas.Where(f => keep.Contains(f.Id)).ToList() is { Count: > 0 } sel ? sel : filas.Take(1).ToList();
        SeleccionCambiada?.Invoke();
    }

    /// <summary>La vista vuelve a marcar en la tabla la selección del VM (después de recargar).</summary>
    public event Action? SeleccionCambiada;

    // ---------- acciones ----------
    private async Task RevisarAsync()
    {
        Ocupado = true;
        IReadOnlyList<CandidataBienInversion> candidatas;
        try { candidatas = await _ctx.Servicio.CandidatasAsync(_ctx.Trabajo); }
        catch (Exception ex) { _dialogos.MostrarErrores("No he podido buscar las compras del grupo 2", [FallosLectura.Grabar(ex, "BienesInversion.Candidatas", "No he podido buscar las compras del grupo 2 que pueden ser bienes de inversión.", "Vuelve a pulsar «Revisar compras del grupo 2» en un momento. Si se repite, pulsa «Copiar» en este aviso y pásaselo a quien te da soporte.")]); return; }
        finally { Ocupado = false; }
        if (candidatas.Count == 0)
        {
            _dialogos.Preguntar("Revisar compras del grupo 2", "No hay compras nuevas que revisar.",
                ["Salen las compras de los últimos 10 ejercicios con un cargo a las cuentas 20 a 23 de 3.005,06 € o más, con IVA de una actividad en prorrata, que aún no están en el libro."],
                new OpcionMensaje("Aceptar", "Cierra el aviso", Principal: true));
            return;
        }
        if (_dialogos.RevisarCompras(candidatas, _ctx.Trabajo.Ejercicio) is not { Count: > 0 } elegidas) return;
        Ocupado = true;
        try
        {
            var r = await _ctx.Servicio.AltaAsync(_ctx.Trabajo, elegidas, _ctx.Actor);
            if (!r.EsCorrecto) { _dialogos.MostrarErrores("No se han pasado las compras al libro", r.Errores); return; }
            _ctx.Avisar($"{Formatos.Plural(r.Valor, "compra pasada", "compras pasadas")} al libro de bienes de inversión.");
        }
        catch (Exception ex) { _dialogos.MostrarErrores("No se han pasado las compras al libro", [FallosLectura.Grabar(ex, "BienesInversion.Alta", "No he podido pasar las compras elegidas al libro de bienes de inversión.")]); }
        finally { Ocupado = false; }
        await CargarAsync();
    }

    private async Task GrabarAsync()
    {
        if (_libro is not { Definitiva: decimal d } l) return;
        var mensaje = l.Lineas.Count > 0
            ? $"Se graba el asiento del 31/12/{l.Ejercicio} por {Formatos.Importe(Math.Abs(l.Calculada))} {(l.Calculada > 0m ? "a favor" : "en contra")}, tal como se ve en la propuesta. Irá a la casilla 43 del 303 del 4T."
            : "Ya no hay nada que regularizar: se borra el asiento que había.";
        if (_dialogos.Preguntar(TextoGrabar.TrimEnd('…'), mensaje,
                [$"Con la prorrata definitiva del {d.ToString("0.##", Formatos.Cultura)} %.", "Repetirlo no duplica: el asiento se rehace con lo que se calcule entonces.", "Después hay que liquidar (o repetir) el 4T: salda la 4729."],
                new OpcionMensaje("Grabar", "Graba el asiento de la propuesta", Principal: true), new OpcionMensaje("Cancelar", "No graba nada", Cancelar: true)) != 0)
            return;
        Ocupado = true;
        try
        {
            var r = await _ctx.Servicio.GrabarAsync(_ctx.Trabajo, _ctx.Actor, l);
            if (!r.EsCorrecto) { _dialogos.MostrarErrores("No se ha grabado la regularización", r.Errores); return; }
            _ctx.Avisar(r.Valor is int id ? $"Regularización de los bienes de inversión grabada en el asiento {id}. Ahora liquida (o repite) el IVA del 4T." : "Borrado el asiento de la regularización de los bienes de inversión.");
        }
        catch (Exception ex) { _dialogos.MostrarErrores("No se ha grabado la regularización", [FallosLectura.Grabar(ex, "BienesInversion.Grabar", "No he podido grabar el asiento de la regularización de los bienes de inversión.")]); }
        finally { Ocupado = false; }
        await CargarAsync();
    }

    private async Task DeshacerAsync()
    {
        var motivo = _dialogos.PedirMotivo($"Deshacer la regularización de los bienes de inversión de {_ctx.Trabajo.Ejercicio}",
            "Se borra su asiento y lo regularizado de cada bien en el ejercicio. Si el 4T ya está liquidado, hay que repetir su liquidación.");
        if (string.IsNullOrWhiteSpace(motivo)) return;
        Ocupado = true;
        try
        {
            var r = await _ctx.Servicio.DeshacerAsync(_ctx.Trabajo, _ctx.Actor, motivo);
            if (!r.EsCorrecto) { _dialogos.MostrarErrores("No se ha deshecho la regularización", r.Errores); return; }
            _ctx.Avisar($"Deshecha la regularización de los bienes de inversión de {_ctx.Trabajo.Ejercicio}.");
        }
        catch (Exception ex) { _dialogos.MostrarErrores("No se ha deshecho la regularización", [FallosLectura.Grabar(ex, "BienesInversion.Deshacer", "No he podido borrar el asiento de la regularización de los bienes de inversión.")]); }
        finally { Ocupado = false; }
        await CargarAsync();
    }

    private async Task NoEsBienAsync()
    {
        var filas = _seleccion.ToList();
        var motivo = _dialogos.PedirMotivo(filas.Count == 1 ? $"No es un bien de inversión: {filas[0].Descripcion}" : $"No son bienes de inversión ({filas.Count} compras)",
            "Se quedan en el libro con este motivo y dejan de contar en la regularización. Por ejemplo: «Es un servicio (comisión de intermediación)» o «No llega a 3.005,06 €». Se puede deshacer.");
        if (string.IsNullOrWhiteSpace(motivo)) return;
        foreach (var f in filas) if (!await CambiarSinRecargarAsync(f, new CambioBienInversion(EsBien: false, Motivo: motivo))) break;
        _ctx.Avisar(filas.Count == 1 ? "Marcada como «no es bien de inversión»." : $"{filas.Count} compras marcadas como «no es bien de inversión».");
        await CargarAsync();
    }

    private async Task EsBienAsync()
    {
        var filas = _seleccion.ToList();
        foreach (var f in filas)
        {
            if (!await CambiarSinRecargarAsync(f, new CambioBienInversion(EsBien: true))) break;
            if (f.Bien.PorcentajeInicial == 0m && _dialogos.PedirPorcentaje($"% del año de compra: {f.Descripcion}",
                    $"Prorrata con la que se dedujo su IVA en {f.Bien.FechaCompra.Year} (la definitiva de ese año, casilla 118 del 390).", 0m) is decimal p)
                await CambiarSinRecargarAsync(f, new CambioBienInversion(PorcentajeInicial: p));
        }
        _ctx.Avisar("Vuelve a contar como bien de inversión.");
        await CargarAsync();
    }

    private async Task CambiarPorcentajeAsync()
    {
        if (Una is not { } f) return;
        if (_dialogos.PedirPorcentaje($"% del año de compra: {f.Descripcion}",
                $"Prorrata con la que se dedujo su IVA en {f.Bien.FechaCompra.Year}: la definitiva de ese año (casilla 118 del 390, la de su sector si había prorrata especial). La regularización compara con ella.",
                f.Bien.PorcentajeInicial) is not decimal p) return;
        await CambiarAsync(f, new CambioBienInversion(PorcentajeInicial: p), $"% del año de compra: {p.ToString("0.##", Formatos.Cultura)} %.");
    }

    private async Task AsociarActivoAsync()
    {
        if (Una is not { } f) return;
        var activos = await _ctx.Servicio.ActivosAsync(_ctx.Trabajo.IdSociedad);
        if (_dialogos.ElegirActivo(activos, f.Bien.IdActivo) is not int id) return;
        await CambiarAsync(f, id == 0 ? new CambioBienInversion(QuitarActivo: true) : new CambioBienInversion(IdActivo: id), id == 0 ? "Quitado el activo." : "Activo asociado.");
    }

    private async Task CambiarAsync(FilaBienInversionVM f, CambioBienInversion cambio, string aviso)
    {
        if (await CambiarSinRecargarAsync(f, cambio)) _ctx.Avisar(aviso);
        await CargarAsync();
    }

    private async Task<bool> CambiarSinRecargarAsync(FilaBienInversionVM f, CambioBienInversion cambio)
    {
        Ocupado = true;
        try
        {
            var r = await _ctx.Servicio.CambiarAsync(f.Id, cambio, _ctx.Actor);
            if (!r.EsCorrecto) { _dialogos.MostrarErrores("No se ha guardado el cambio", r.Errores); return false; }
            return true;
        }
        catch (Exception ex) { _dialogos.MostrarErrores("No se ha guardado el cambio", [FallosLectura.Grabar(ex, "BienesInversion.Cambiar", "No he podido guardar el cambio en el bien de inversión.")]); return false; }
        finally { Ocupado = false; }
    }

    private async Task VerAsync(int? id)
    {
        if (id is int i && _ctx.VerAsiento is { } ver) await ver(i);
    }
}
