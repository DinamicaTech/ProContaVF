using System.IO;
using System.Collections.ObjectModel;
using System.Windows.Input;
using ProConta.Facturacion.Ventas;
using ProConta.UI.Base.Comandos;
using ProConta.UI.Base.Contenedor;
using ProConta.UI.Base.Controles;
using ProConta.UI.Base.Formato;
using ProConta.UI.Base.Modelos;

namespace ProConta.Facturacion.UI.VistaModelos;

/// <summary>Qué es una fila de la tabla del informe: el rótulo de un piso, una reserva, el total del piso o el total a declarar.</summary>
public enum TipoFilaImpuesto
{
    Piso,
    Reserva,
    Subtotal,
    Total
}

/// <summary>Una fila de la tabla del informe del impuesto turístico.</summary>
public sealed class FilaImpuestoVM : ModeloVista
{
    private FilaImpuestoVM(TipoFilaImpuesto tipo) => Tipo = tipo;

    public TipoFilaImpuesto Tipo { get; }
    public LineaImpuestoTuristico? Linea { get; private init; }
    public bool EsPiso => Tipo == TipoFilaImpuesto.Piso;
    public bool EsTotal => Tipo is TipoFilaImpuesto.Subtotal or TipoFilaImpuesto.Total;
    public bool EsTotalGeneral => Tipo == TipoFilaImpuesto.Total;

    /// <summary>Reserva que no suma (anulada o sin personas): se ve atenuada.</summary>
    public bool FueraDelCalculo => Linea is { Suma: false };

    public string Venta { get; private init; } = "";
    public string Origen { get; private init; } = "";
    public string Huesped { get; private init; } = "";
    public string Entrada { get; private init; } = "";
    public string Salida { get; private init; } = "";
    public string Noches { get; private init; } = "";
    public string NochesGravadas { get; private init; } = "";
    public string Personas { get; private init; } = "";
    public string Menores { get; private init; } = "";
    public string Estancias { get; private init; } = "";
    public string Tarifa { get; private init; } = "";
    public string Cuota { get; private init; } = "";
    public string Recargo { get; private init; } = "";
    public string Total { get; private init; } = "";
    public string Observaciones { get; private init; } = "";

    /// <summary>Lo que pagó el huésped en la web de huéspedes, IVA incluido (enlace-para-el-huesped).</summary>
    public string Cobrado { get; private init; } = "";

    public static FilaImpuestoVM DePiso(PisoImpuestoTuristico p) => new(TipoFilaImpuesto.Piso) { Venta = $"{p.Piso} · {p.Municipio}" };

    public static FilaImpuestoVM DeReserva(LineaImpuestoTuristico l)
    {
        var suma = l.Suma && !l.Exenta && l.TarifaTotal > 0m;
        return new(TipoFilaImpuesto.Reserva)
        {
            Linea = l,
            Venta = l.IdVentaPorFacturar.ToString(Formatos.Cultura),
            Origen = l.Origen,
            Huesped = l.Huesped ?? "",
            Entrada = Formatos.Fecha(l.Entrada),
            Salida = Formatos.Fecha(l.Salida),
            Noches = l.Noches.ToString(Formatos.Cultura),
            NochesGravadas = l.Suma ? l.NochesGravadas.ToString(Formatos.Cultura) : "",
            Personas = l.Personas?.ToString(Formatos.Cultura) ?? "—",
            Menores = l.Suma && l.Menores > 0 ? l.Menores.ToString(Formatos.Cultura) : "",
            Estancias = l.Suma ? l.Estancias.ToString(Formatos.Cultura) : "",
            Tarifa = suma ? (l.RecargoMunicipal == 0m ? Formatos.Importe(l.TarifaGeneral) : $"{Formatos.Importe(l.TarifaGeneral)} + {Formatos.Importe(l.RecargoMunicipal)}") : "",
            Cuota = l.Suma ? Formatos.Importe(l.Cuota) : "",
            Recargo = l.Suma ? Formatos.Importe(l.Recargo) : "",
            Total = l.Suma ? Formatos.Importe(l.Total) : "",
            Observaciones = string.Join(" · ", l.Observaciones),
            Cobrado = l.Cobrado is decimal c ? Formatos.Importe(c) + (l.CobradoEnMetalico ? " (metálico)" : "") : "",
        };
    }

    public static FilaImpuestoVM DeTotal(string texto, int estancias, decimal cuota, decimal recargo, bool general) => new(general ? TipoFilaImpuesto.Total : TipoFilaImpuesto.Subtotal)
    {
        Venta = texto,
        Estancias = estancias.ToString(Formatos.Cultura),
        Cuota = Formatos.Importe(cuota),
        Recargo = Formatos.Importe(recargo),
        Total = Formatos.Importe(cuota + recargo),
    };
}

/// <summary>Un semestre del selector.</summary>
public sealed class SemestreVM(ImpuestoTuristicoVM vm, SemestreTuristico semestre, string ayuda) : ModeloVista
{
    public SemestreTuristico Semestre { get; } = semestre;
    public string Texto => Semestre.Texto;
    public string Ayuda { get; } = ayuda;

    public bool Elegido
    {
        get => vm.Semestre == Semestre;
        set { if (value && vm.Semestre != Semestre) _ = vm.CargarAsync(Semestre); }
    }

    internal void Refrescar() => Avisar(nameof(Elegido));
}

/// <summary>Una fila de las cifras para el modelo 950, con sus botones «Copiar».</summary>
public sealed class CifraVM(ImpuestoTuristicoVM vm, CifraModelo950? cifra, InformeImpuestoTuristico informe) : ModeloVista
{
    public bool EsTotal => cifra is null;
    public string Piso => cifra?.Piso ?? "Total a ingresar";
    public string Tarifa => cifra?.TextoTarifa ?? "";
    public string Estancias => (cifra?.Estancias ?? informe.Estancias).ToString(Formatos.Cultura);
    public string Exentas => (cifra?.EstanciasExentas ?? informe.EstanciasExentas).ToString(Formatos.Cultura);
    public string Cuota => Formatos.Importe(cifra?.Cuota ?? informe.Cuota);
    public string Recargo => Formatos.Importe(cifra?.Recargo ?? informe.Recargo);
    public string Total => Formatos.Importe(cifra?.Total ?? informe.Total);
    public bool PuedeCopiar => cifra is not null;
    public ICommand CopiarEstanciasCommand { get; } = new ComandoDelegado(() => vm.Copiar((cifra?.Estancias ?? 0).ToString(Formatos.Cultura), "las estancias"));
    public ICommand CopiarCuotaCommand { get; } = new ComandoDelegado(() => vm.Copiar(Formatos.Numero(cifra?.Cuota ?? 0m), "la cuota"));
    public ICommand CopiarRecargoCommand { get; } = new ComandoDelegado(() => vm.Copiar(Formatos.Numero(cifra?.Recargo ?? 0m), "el recargo"));
}

/// <summary>
/// Pantalla Ventas › «Impuesto turístico» (facturacion/reservas/impuesto-turistico, maqueta v4 vista 1): el semestre elegido con su estado y su
/// plazo, las cifras principales, el aviso de las reservas sin personas, la tabla por piso con subtotales y total, las cifras para copiar en el
/// modelo 950, cómo se ha calculado, «Marcar como presentado…», «Exportar a Excel» y «Abrir la web de la ATC». Permiso MODELOS.IMPUESTO_TURISTICO.
/// </summary>
public sealed class ImpuestoTuristicoVM : ModeloVista, IPestanaTrabajo
{
    /// <summary>Trámite del modelo 950 en la web de la Agència Tributària de Catalunya.</summary>
    public const string WebAtc = "https://atc.gencat.cat/ca/tributs/ieet/tramit-ieet/";

    private readonly ModuloFacturacion _modulo;
    private readonly ServicioImpuestoTuristico _servicio;
    private object? _vista;
    private EstadoVista _estado = EstadoVista.Cargando;
    private string _mensajeEstado = "";
    private InformeImpuestoTuristico? _informe;
    private SemestreTuristico _semestre;
    private int _cargas;

    internal ImpuestoTuristicoVM(ModuloFacturacion modulo, ServicioImpuestoTuristico servicio)
    {
        _modulo = modulo;
        _servicio = servicio;
        // Por defecto, el semestre que toca declarar (en su plazo o en los 15 días anteriores) o el que está en curso.
        var hoy = servicio.Hoy;
        var anterior = SemestreTuristico.De(hoy).Anterior;
        _semestre = hoy >= anterior.PlazoDesde.AddDays(-15) && hoy <= anterior.PlazoHasta ? anterior : SemestreTuristico.De(hoy);
        RefrescarCommand = new ComandoDelegado(() => _ = CargarAsync());
        MarcarPresentadoCommand = new ComandoDelegado(() => _ = MarcarPresentadoAsync(), () => _informe is not null);
        ExportarCommand = new ComandoDelegado(Exportar, () => _informe is { Reservas: > 0 });
        AbrirAtcCommand = new ComandoDelegado(() => _modulo.Dialogos.AbrirWeb(WebAtc));
        ImportarFicherosCommand = new ComandoDelegado(() => _ = ImportarFicherosAsync(), () => _modulo.FicherosAvaibook is not null);
        CompletarAManoCommand = new ComandoDelegado(() => _modulo.AbrirVentasSinPersonas(), () => _modulo.Ventas is not null);
        SemestreAnteriorCommand = new ComandoDelegado(() => _ = CargarAsync(Semestres.FirstOrDefault()?.Semestre.Anterior ?? _semestre.Anterior));
    }

    // ---------- pestaña ----------

    public string Titulo => "Impuesto turístico";
    public string Ayuda => $"Impuesto turístico de Cataluña de {_modulo.Servicios.RazonSocial}";
    public string Icono => "doc";
    public bool TieneCambios => false;
    public bool GuardadoFallido => false;
    public object Vista => _vista ??= new Vistas.VistaImpuestoTuristico { DataContext = this };
    public IReadOnlyList<string> DescribirCambios() => [];
    public Task<bool> GuardarAsync() => Task.FromResult(true);
    public void Descartar() { }
    public void AlCerrar() => _modulo.ImpuestoTuristicoCerrado();

    // ---------- estado ----------

    public EstadoVista Estado { get => _estado; private set => Fijar(ref _estado, value); }
    public string TituloEstado => Estado switch
    {
        EstadoVista.Vacio => $"No hay reservas de pisos con tarifa en {_semestre.Texto.ToLower(Formatos.Cultura)}",
        EstadoVista.Error => "No he podido calcular el impuesto turístico",
        EstadoVista.Cargando => "Calculando el impuesto turístico…",
        _ => ""
    };
    public string MensajeEstado { get => _mensajeEstado; private set => Fijar(ref _mensajeEstado, value); }
    public string? AccionEstado => Estado == EstadoVista.Error ? "Reintentar" : null;
    public ICommand? ComandoEstado => Estado == EstadoVista.Error ? RefrescarCommand : null;

    // ---------- semestre ----------

    public SemestreTuristico Semestre => _semestre;
    public ObservableCollection<SemestreVM> Semestres { get; } = [];

    /// <summary>«Presentado el 14/10/2026», «En plazo», «En curso», «Reservas futuras»…</summary>
    public string TextoEstadoSemestre
    {
        get
        {
            if (_informe?.FechaPresentacion is DateTime f) return $"Presentado el {Formatos.Fecha(f)}";
            var hoy = _servicio.Hoy;
            if (hoy < _semestre.Inicio) return "Reservas futuras";
            if (hoy <= _semestre.Fin) return "En curso";
            if (hoy < _semestre.PlazoDesde) return "Terminado";
            if (hoy <= _semestre.PlazoHasta) return "En plazo";
            return "Plazo terminado, sin marcar";
        }
    }

    /// <summary>Color del estado: presentado (verde), en curso o en plazo (azul), plazo terminado (ámbar), futuras (gris).</summary>
    public string ClaseEstadoSemestre => _informe?.Presentado == true ? "ok" : _servicio.Hoy > _semestre.PlazoHasta ? "aviso" : _servicio.Hoy < _semestre.Inicio ? "gris" : "azul";

    public string TextoPlazo => _semestre.TextoPlazo;
    public bool Presentado => _informe?.Presentado == true;
    public string TextoMarcar => Presentado ? "Desmarcar como presentado…" : "Marcar como presentado…";

    // ---------- cifras ----------

    public string Reservas => (_informe?.Lineas.Count(l => l.Suma) ?? 0).ToString(Formatos.Cultura);
    public string DetalleReservas => _informe is { FueraDelCalculo: > 0 } i ? $"{i.FueraDelCalculo} fuera del cálculo" : "todas calculadas";
    public string Estancias => (_informe?.Estancias ?? 0).ToString(Formatos.Cultura);
    public string DetalleEstancias => $"personas × noches, con el tope de {_informe?.Parametros.TopeNoches ?? 7}";
    public string Cuota => $"{Formatos.Importe(_informe?.Cuota ?? 0m)}";
    public string DetalleCuota => $"{Formatos.Plural(_informe?.EstanciasExentas ?? 0, "estancia exenta", "estancias exentas")} (menores)";
    public string TituloRecargo => _informe?.MunicipiosConRecargo is { Length: > 0 } m ? $"Recargo de {m}" : "Recargo municipal";
    public string Recargo => $"{Formatos.Importe(_informe?.Recargo ?? 0m)}";
    public string DetalleRecargo
    {
        get
        {
            if (_informe is null) return "";
            var desde = _informe.Parametros.Tarifas.Where(t => t.RecargoMunicipal > 0m).Select(t => t.Desde).DefaultIfEmpty().Min();
            return _informe.Recargo != 0m && desde != default ? $"desde el {Formatos.Fecha(desde)}" : "no se aplica en el semestre";
        }
    }
    public string Total => $"{Formatos.Importe(_informe?.Total ?? 0m)}";
    public string DetalleTotal => $"modelo 950 · {_semestre.Texto.ToLower(Formatos.Cultura)}";

    public int SinPersonas => _informe?.SinPersonas ?? 0;
    public bool HaySinPersonas => SinPersonas > 0;
    public string TextoSinPersonas => $"{Formatos.Plural(SinPersonas, "reserva sin número de personas", "reservas sin número de personas")}.";

    /// <summary>Hay algo que decir de la web de huéspedes: algún cobro o alguna reserva con tasa pendiente.</summary>
    public bool HayCobrosWeb => _informe is { } i && (i.ReservasCobradas > 0 || i.ReservasPendientesCobro > 0);

    /// <summary>Lo cobrado en la web y en metálico (marcado en el planning) y lo que queda (enlace-para-el-huesped, planilla-de-reservas/planning).</summary>
    public string TextoCobrosWeb => _informe is not { } i ? ""
        : $"Tasa cobrada: {Formatos.Importe(i.Cobrado)} € (IVA incluido) de {Formatos.Plural(i.ReservasCobradas, "reserva", "reservas")}: " +
          $"{Formatos.Importe(i.CobradoWeb)} € en la web y {Formatos.Importe(i.CobradoMetalico)} € en metálico ({Formatos.Plural(i.ReservasCobradasMetalico, "reserva", "reservas")}). " +
          $"Sin cobrar: {Formatos.Plural(i.ReservasPendientesCobro, "reserva", "reservas")}, {Formatos.Importe(i.PendienteCobro)} € de tasa sin IVA.";

    public ObservableCollection<FilaImpuestoVM> Filas { get; } = [];
    public ObservableCollection<CifraVM> Cifras { get; } = [];
    public ObservableCollection<string> ComoSeHaCalculado { get; } = [];

    // ---------- carga ----------

    public async Task CargarAsync(SemestreTuristico? semestre = null)
    {
        if (semestre is { } s) _semestre = s;
        var carga = ++_cargas;
        if (_informe is null) Estado = EstadoVista.Cargando;
        try
        {
            var r = await _servicio.InformeAsync(_modulo.Servicios.Trabajo.IdSociedad, _semestre);
            if (carga != _cargas) return;
            if (!r.EsCorrecto)
            {
                Estado = EstadoVista.Error;
                MensajeEstado = string.Join(" ", r.Errores.Select(e => e.TextoOperador()));
                Avisar(nameof(TituloEstado), nameof(AccionEstado), nameof(ComandoEstado));
                return;
            }
            Mostrar(r.Valor);
        }
        catch (Exception ex) when (ex is ProConta.Datos.Persistencia.ExcepcionDatos or InvalidOperationException)
        {
            if (carga != _cargas) return;
            Estado = EstadoVista.Error;
            MensajeEstado = ex is ProConta.Datos.Persistencia.ExcepcionDatos d ? d.Error.TextoOperador()
                : ProConta.Datos.Persistencia.ErrorDeExcepcion.Texto(ex, "No he podido calcular el impuesto turístico.", "Ha fallado algo inesperado al leer las reservas.", "Pulsa «Reintentar»; si se repite, avisa a quien te da soporte.");
            Avisar(nameof(TituloEstado), nameof(AccionEstado), nameof(ComandoEstado));
        }
    }

    private void Mostrar(InformeImpuestoTuristico informe)
    {
        _informe = informe;
        // Selector: los dos semestres anteriores, el actual y el siguiente (y el elegido, si es otro).
        var actual = SemestreTuristico.De(_servicio.Hoy);
        var lista = new[] { actual.Anterior.Anterior, actual.Anterior, actual, actual.Siguiente }.ToList();
        if (!lista.Contains(_semestre)) lista.Insert(0, _semestre);
        Semestres.Clear();
        foreach (var s in lista.OrderBy(x => x.Inicio))
            Semestres.Add(new SemestreVM(this, s, $"Reservas con entrada del {Formatos.Fecha(s.Inicio)} al {Formatos.Fecha(s.Fin)}; {s.TextoPlazo.ToLower(Formatos.Cultura)}"));

        Filas.Clear();
        foreach (var p in informe.Pisos)
        {
            Filas.Add(FilaImpuestoVM.DePiso(p));
            foreach (var l in p.Lineas) Filas.Add(FilaImpuestoVM.DeReserva(l));
            Filas.Add(FilaImpuestoVM.DeTotal($"Total {p.Piso}", p.Estancias, p.Cuota, p.Recargo, general: false));
        }
        if (informe.Pisos.Count > 0) Filas.Add(FilaImpuestoVM.DeTotal("Total a declarar", informe.Estancias, informe.Cuota, informe.Recargo, general: true));

        Cifras.Clear();
        foreach (var c in informe.Cifras950) Cifras.Add(new CifraVM(this, c, informe));
        if (informe.Cifras950.Count > 0) Cifras.Add(new CifraVM(this, null, informe));

        ComoSeHaCalculado.Clear();
        foreach (var t in Explicacion(informe)) ComoSeHaCalculado.Add(t);

        Estado = informe.Reservas == 0 ? EstadoVista.Vacio : EstadoVista.Contenido;
        MensajeEstado = informe.Reservas == 0
            ? "Solo entran las ventas por facturar de pisos cuyo municipio (en la ficha del activo) tiene tarifa en Parámetros y tablas › Impuesto turístico."
            : "";
        Avisar(nameof(Semestre), nameof(TextoEstadoSemestre), nameof(ClaseEstadoSemestre), nameof(TextoPlazo), nameof(Presentado), nameof(TextoMarcar),
            nameof(Reservas), nameof(DetalleReservas), nameof(Estancias), nameof(DetalleEstancias), nameof(Cuota), nameof(DetalleCuota), nameof(TituloRecargo),
            nameof(Recargo), nameof(DetalleRecargo), nameof(Total), nameof(DetalleTotal), nameof(SinPersonas), nameof(HaySinPersonas), nameof(TextoSinPersonas), nameof(HayCobrosWeb), nameof(TextoCobrosWeb),
            nameof(TituloEstado), nameof(AccionEstado), nameof(ComandoEstado));
        CommandManager.InvalidateRequerySuggested();
    }

    /// <summary>Los puntos de «Cómo se ha calculado».</summary>
    internal static IReadOnlyList<string> Explicacion(InformeImpuestoTuristico i)
    {
        var s = i.Semestre;
        var p = i.Parametros;
        var lineas = i.Lineas.ToList();
        var tarifas = lineas.Where(l => l.Suma && l.TarifaTotal > 0m).Select(l => (l.Municipio, l.TarifaGeneral, l.RecargoMunicipal)).Distinct().ToList();
        var tope = lineas.Count(l => l.Suma && l.Noches > p.TopeNoches);
        var r = new List<string>
        {
            $"Entran las reservas con entrada del {Formatos.Fecha(s.Inicio)} al {Formatos.Fecha(s.Fin)}, de todos los orígenes (Airbnb y Booking no lo ingresan), de los pisos cuyo municipio tiene tarifa.",
        };
        foreach (var t in tarifas)
            r.Add($"Tarifa en {t.Municipio}: {Formatos.Importe(t.TarifaGeneral)} por persona y noche" +
                  (t.RecargoMunicipal > 0m ? $" más {Formatos.Importe(t.RecargoMunicipal)} de recargo municipal." : ", sin recargo municipal."));
        if (tarifas.Count > 1) r.Add("Cada reserva paga la tarifa vigente el día de entrada (el impuesto se devenga al empezar la estancia) y entra entera en el semestre de ese día.");
        else r.Add("Cada reserva entra entera en el semestre de su día de entrada, con la tarifa de ese día.");
        r.Add($"Cuota = (personas − menores de {p.EdadExenta}) × noches, como mucho {p.TopeNoches} por estancia; la cuota y el recargo de cada reserva se redondean a céntimos y los totales son su suma.");
        r.Add(tope > 0 ? $"{Formatos.Plural(tope, "reserva", "reservas")} de más de {p.TopeNoches} noches: solo pagan {p.TopeNoches}." : $"Ninguna reserva supera las {p.TopeNoches} noches.");
        r.Add("Las anuladas y las que no tienen personas se listan pero no suman; una estancia marcada como exenta suma 0.");
        r.Add("Los menores salen de lo apuntado a mano, de la edad de los viajeros registrados o de los «Niños» de la reserva, por ese orden. Se cargan con «Importar ficheros de Avaibook…» en Ventas por facturar.");
        return r;
    }

    // ---------- acciones ----------

    public ICommand RefrescarCommand { get; }
    public ICommand MarcarPresentadoCommand { get; }
    public ICommand ExportarCommand { get; }
    public ICommand AbrirAtcCommand { get; }
    public ICommand ImportarFicherosCommand { get; }
    public ICommand CompletarAManoCommand { get; }
    public ICommand SemestreAnteriorCommand { get; }

    internal void Copiar(string texto, string que)
    {
        if (_modulo.Dialogos.CopiarTexto(texto)) _modulo.Avisar($"Copiado {que}: {texto}");
        else _modulo.Avisar("No he podido usar el portapapeles: otro programa lo tiene ocupado. Vuelve a pulsar «Copiar».");
    }

    private async Task MarcarPresentadoAsync()
    {
        if (_informe is not { } informe) return;
        var sociedad = _modulo.Servicios.Trabajo.IdSociedad;
        if (informe.Presentado)
        {
            if (_modulo.Dialogos.Preguntar("Desmarcar como presentado", $"El semestre {_semestre.Texto.ToLower(Formatos.Cultura)} dejará de constar como presentado y, si está en plazo, volverá el aviso de Inicio.", null,
                    new OpcionMensaje("Cancelar", "No cambia nada", Cancelar: true), new OpcionMensaje("Desmarcar", "Borra la fecha de presentación guardada", Peligro: true)) != 1) return;
            await Resultado(await _servicio.MarcarPresentadoAsync(sociedad, _semestre, null, null, _modulo.Servicios.Actor), "Semestre desmarcado.");
            return;
        }
        var hoy = _servicio.Hoy;
        var fecha = _modulo.Dialogos.PedirFechaPresentacion("Marcar como presentado",
            $"Guarda la fecha en que presentaste el modelo 950 de {_semestre.TextoLargo} ({Formatos.Importe(informe.Total)} según este informe). El aviso de Inicio deja de salir. Se puede desmarcar después.",
            hoy < _semestre.Inicio ? _semestre.Inicio : hoy, _semestre.Inicio, hoy);
        if (fecha is not DateTime f) return;
        await Resultado(await _servicio.MarcarPresentadoAsync(sociedad, _semestre, f, informe.Total, _modulo.Servicios.Actor), $"Semestre marcado como presentado el {Formatos.Fecha(f)}.");
    }

    private async Task Resultado(ProConta.Nucleo.Resultados.Resultado r, string aviso)
    {
        if (!r.EsCorrecto)
        {
            _modulo.Dialogos.MostrarErrores("No se ha guardado", r.Errores);
            return;
        }
        _modulo.Avisar(aviso);
        _modulo.ImpuestoTuristicoCambiado();
        await CargarAsync();
    }

    private void Exportar()
    {
        if (_informe is not { } informe) return;
        var carpeta = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        var ruta = _modulo.Dialogos.PedirRutaGuardar("Exportar el impuesto turístico a Excel", carpeta,
            ExportadorImpuestoTuristicoExcel.NombreFichero(_semestre, DateTime.Now), "Libro de Excel (*.xlsx)|*.xlsx");
        if (ruta is null) return;
        try
        {
            ExportadorImpuestoTuristicoExcel.Exportar(informe, _modulo.Servicios.RazonSocial, ruta);
            if (_modulo.Dialogos.Preguntar("Exportado a Excel", $"He guardado el semestre en {ruta}: la hoja «Reservas» con el cálculo de cada reserva y la hoja «Cifras 950».", null,
                    new OpcionMensaje("Cerrar", "Cierra el aviso", Cancelar: true), new OpcionMensaje("Abrir el Excel", "Abre el libro con Excel", Principal: true)) == 1)
                _modulo.Dialogos.AbrirArchivo(ruta);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _modulo.Dialogos.MostrarErrores("No se ha exportado", [ProConta.Datos.Persistencia.ErrorDeExcepcion.Explicar(ex, "ImpuestoTuristico.ExcelNoGuardado",
                $"No he podido guardar {Path.GetFileName(ruta)}.", "El fichero está abierto en Excel o la carpeta no deja escribir.",
                "Cierra el fichero en Excel (o elige otro nombre o carpeta) y vuelve a «Exportar a Excel».", ruta)]);
        }
    }

    private async Task ImportarFicherosAsync()
    {
        if (_modulo.FicherosAvaibook is not { } importador) return;
        var sociedad = _modulo.Servicios.Trabajo.IdSociedad;
        var web = await importador.WebReservasAsync(sociedad);
        var aplicado = _modulo.Dialogos.ImportarFicherosAvaibook(web, f => importador.AnalizarAsync(sociedad, f, _modulo.Servicios.Actor),
            f => importador.AplicarAsync(sociedad, f, _modulo.Servicios.Actor));
        if (aplicado is null) return;
        _modulo.Avisar($"Ficheros de Avaibook aplicados: {Formatos.Plural(aplicado.Cambios.Count, "venta actualizada", "ventas actualizadas")}.");
        _modulo.RefrescarVentas();
        await CargarAsync();
    }
}
