using ProConta.UI.Base.Atajos;
using System.Collections.ObjectModel;
using System.Windows.Input;
using ProConta.Contabilidad.Mayor;
using ProConta.UI.Base.Comandos;
using ProConta.UI.Base.Controles;
using ProConta.UI.Base.Formato;
using ProConta.UI.Base.Modelos;
using ProConta.UI.Base.Preferencias;

namespace ProConta.Contabilidad.UI.Mayor;

/// <summary>Lo que necesita una pantalla del Mayor: la fuente, la sociedad y el ejercicio de trabajo.</summary>
/// <param name="Motor">Motor de asientos para las acciones que cambian apuntes (punteo, número de factura, concepto y cuenta); sin él, el Mayor es de solo consulta.</param>
/// <param name="Actor">Operador que firma los cambios y las marcas de cuadre.</param>
/// <param name="Numeracion">Lectura de la numeración de facturas, para la vista Mensual: qué apuntes son del banco, la fecha de cada factura y las
/// subcuentas de plataformas. Sin ella, la vista lo deduce del concepto y de la fecha del libro de IVA.</param>
/// <param name="Centros">Centros de coste de la sociedad, para «Asignar centro de coste…»; sin ellos, la opción sale desactivada.</param>
public sealed record ContextoMayor(IFuenteMayor Fuente, string IdSociedad, int EjercicioTrabajo, string RazonSocial,
    ProConta.Contabilidad.Asientos.IMotorAsientos? Motor = null, ProConta.Nucleo.Auditoria.Actor? Actor = null,
    ProConta.Contabilidad.Mayor.Numeracion.IFuenteNumeracion? Numeracion = null, ProConta.Contabilidad.CentrosCoste.ICatalogoCentrosCoste? Centros = null);

/// <summary>Diálogos del Mayor (los implementa <see cref="DialogosMayor"/>; las pruebas pueden sustituirlos).</summary>
public interface IDialogosMayor
{
    /// <summary>Selector de cuentas: devuelve el código elegido (subcuenta o código corto) o null.</summary>
    string? ElegirCuenta(SelectorCuentasVM selector, string titulo);
    void VerAsiento(AsientoMayor asiento, Action<string> abrirMayor);
    /// <summary>La ventana del asiento con botones propios («Ver la factura», «Ver la línea N43»): cierran la ventana y hacen su acción.</summary>
    void VerAsiento(AsientoMayor asiento, Action<string> abrirMayor, IReadOnlyList<BotonVisorAsiento> botones) => VerAsiento(asiento, abrirMayor);
    /// <summary>La ventana del asiento con sus cambios, para el pie de la vista común («Último cambio»).</summary>
    void VerAsiento(AsientoMayor asiento, Action<string> abrirMayor, IReadOnlyList<BotonVisorAsiento> botones, IReadOnlyList<Diario.CambioFichaDiario> cambios) =>
        VerAsiento(asiento, abrirMayor, botones);
    void VerHistorial(FilaMayor fila, IReadOnlyList<CambioApunteMayor> cambios);
    void Error(string titulo, string mensaje);

    /// <summary>
    /// Aviso común de errores (usabilidad/mensajes-de-error-que-no-lleven-a-callejon-sin-salida): cada error con su causa, «Qué hacer»
    /// y su detalle técnico copiable. En pruebas cae en <see cref="Error"/> con el texto completo de cada error.
    /// </summary>
    void MostrarErrores(string titulo, IReadOnlyList<ProConta.Nucleo.Resultados.Error> errores) =>
        Error(titulo, string.Join(Environment.NewLine, errores.Select(e => e.TextoOperador())));

    /// <summary>
    /// «Rellenar con…» de las recientes (contabilidad/mayor 2026-12-11): el selector de cuentas con sus filtros, que devuelve las subcuentas de la
    /// lista filtrada (<see cref="SelectorCuentasVM.SubcuentasRelleno"/>) en lugar de una sola. Null si se cancela.
    /// </summary>
    IReadOnlyList<string>? ElegirCuentasParaRellenar(SelectorCuentasVM selector, string titulo) => null;

    /// <summary>Pide un texto (número de factura, concepto o comentario) y, si <paramref name="pideMotivo"/>, el motivo. Null si se cancela.</summary>
    (string Valor, string Motivo)? PedirTexto(string titulo, string explicacion, string etiqueta, string? inicial, int longitud, bool pideMotivo, bool valorObligatorio);

    /// <summary>«Asignar centro de coste…»: el centro (o «Sin centro») y el motivo, con el diálogo común del Diario. Null si se cancela.</summary>
    (Diario.CentroDiario Centro, string Motivo)? ElegirCentro(IReadOnlyList<Diario.CentroDiario> centros, string explicacion) => null;

    /// <summary>Pide el motivo de un cambio; null si se cancela.</summary>
    string? PedirMotivo(string titulo, string explicacion);

    /// <summary>Paso previo de «Cambiar la subcuenta…»: qué lado de las filas cambia (la cuenta del Mayor o la contrapartida). Null si se cancela.</summary>
    LadoCambioSubcuenta? ElegirLadoSubcuenta(string titulo, IReadOnlyList<OpcionLadoSubcuenta> lados);

    /// <summary>Cuadre de una cuenta: casilla «Cuenta cuadrada» y notas. Null si se cancela.</summary>
    (bool Cuadrada, string Notas)? EditarCuadre(string cuenta, bool cuadrada, string? notas, string informacion);
}

/// <summary>
/// Cuenta de la lista de recientes del operador. Se guardan el código y el nombre; el saldo (el de los ejercicios elegidos en la vista, con la
/// apertura, como la columna Saldo del selector) se calcula al cargar el Mayor y no se guarda (contabilidad/mayor 2026-12-11).
/// </summary>
public sealed class CuentaReciente(string codigo, string nombre) : ModeloVista
{
    private decimal? _saldo;

    public string Codigo { get; } = codigo;
    public string Nombre { get; } = nombre;

    [System.Text.Json.Serialization.JsonIgnore]
    public decimal? Saldo { get => _saldo; set { if (Fijar(ref _saldo, value)) Avisar(nameof(TextoSaldo), nameof(Ayuda)); } }

    [System.Text.Json.Serialization.JsonIgnore]
    public string TextoSaldo => _saldo is { } s ? Formatos.Saldo(s) : "";

    [System.Text.Json.Serialization.JsonIgnore]
    public string Ayuda => $"{Codigo} {Nombre}" + (_saldo is { } s ? $" · saldo {Formatos.Saldo(s)} en los ejercicios elegidos" : "") +
                           " · clic: ver solo esta · Ctrl+clic: añadirla o quitarla del mayor combinado · Supr: quitarla de las recientes";
}

/// <summary>Subcuenta del tercero en el panel del Mayor embebido, con su papel (Cliente, Acreedor, Retención dividendos…).</summary>
public sealed record CuentaTercero(string Codigo, string Nombre, string Papel)
{
    public string Ayuda => $"{Codigo} {Nombre} · {Papel} · clic: ver solo esta · Ctrl o Mayús+clic: elegir varias para el mayor fusionado";
}

/// <summary>Un ejercicio del selector de ejercicios (selección múltiple).</summary>
public sealed class OpcionEjercicioVM(EjercicioMayor e, bool marcado) : ModeloVista
{
    private bool _marcado = marcado;
    public EjercicioMayor Ejercicio { get; } = e;
    public string Texto => Ejercicio.Cerrado ? $"{Ejercicio.Ejercicio} · cerrado" : Ejercicio.Ejercicio.ToString();
    public string Ayuda => Ejercicio.Cerrado ? $"Ejercicio {Ejercicio.Ejercicio} cerrado: sus apuntes se ven en solo consulta" : $"Ejercicio {Ejercicio.Ejercicio}";
    public bool Marcado { get => _marcado; set => Fijar(ref _marcado, value); }
}

/// <summary>Etiqueta de filtro con su comando de quitar.</summary>
public sealed record EtiquetaVM(EtiquetaMayor Etiqueta, ICommand Quitar)
{
    public string Texto => Etiqueta.Texto;
    public string Ayuda => Etiqueta.Ayuda;
}

/// <summary>
/// Modelo de vista del Mayor (contabilidad/mayor): el mismo para la pestaña Contabilidad › Mayor y para el Mayor embebido en la
/// ficha de terceros (sin recientes; lo que sale de sus cuentas se abre en una pestaña del Mayor). Toda la lógica de cálculo
/// está en <see cref="SesionMayor"/>, así que el embebido y el completo coinciden bajo iguales filtros.
/// </summary>
public sealed class MayorVM : ModeloVista
{
    /// <summary>
    /// Tope de la lista de recientes en el uso normal. Si «Rellenar con…» la ha dejado más larga, mientras pase de este número las cuentas que se
    /// abren se añaden arriba sin quitar ninguna (hasta <see cref="SelectorCuentasVM.MaximoRelleno"/>); con 30 o menos vuelve el recorte.
    /// </summary>
    public const int MaximoRecientes = 30;
    private const string ClaveRecientes = "mayor.recientes";
    private const string ClaveEjercicios = "mayor.ejercicios";

    private readonly ContextoMayor _ctx;
    private readonly IDialogosMayor _dialogos;
    private readonly Action<string> _avisar;
    private readonly SesionMayor _sesion;
    private readonly IPreferenciasOperador _prefs;
    private readonly IReadOnlyList<string>? _cuentasFijas;
    private readonly IReadOnlyDictionary<string, string> _papeles;
    private bool _iniciado;
    private EstadoVista _estado = EstadoVista.Vacio;
    private string _tituloEstado = "Elige una cuenta";
    private string _mensajeEstado = $"Escribe un código o parte del nombre en el selector de cuentas ({CatalogoAtajos.Actual.Tecla("Mayor.ElegirCuenta")}), o elige una de tus recientes. Un código corto, como 572, muestra todas sus subcuentas juntas.";
    private string? _accionEstado = "Elegir cuenta…";
    private ICommand? _comandoEstado;
    private IReadOnlyList<FilaMayorVM> _filas = [];
    private string? _texto;
    private string _textoSeleccion = "";
    private FiltroCuentasMayor _filtroSelector = new();
    private bool _ocupado;

    public MayorVM(ContextoMayor contexto, IDialogosMayor dialogos, Action<string> avisar, IReadOnlyList<string>? cuentasFijas = null, IPreferenciasOperador? preferencias = null,
        IReadOnlyDictionary<string, string>? papeles = null)
    {
        _papeles = papeles ?? new Dictionary<string, string>();
        _ctx = contexto;
        _dialogos = dialogos;
        _avisar = avisar;
        _cuentasFijas = cuentasFijas;
        _prefs = preferencias ?? PreferenciasOperador.Actual;
        _sesion = new SesionMayor(contexto.Fuente, contexto.IdSociedad);
        ElegirCuentaCommand = new ComandoDelegado(() => _ = ElegirCuentaAsync(anadir: false), () => !Embebido);
        AnadirCuentaCommand = new ComandoDelegado(() => _ = ElegirCuentaAsync(anadir: true), () => !Embebido && _sesion.Cuentas.Count > 0);
        AnteriorCommand = new ComandoDelegado(() => _ = MoverAsync(-1), () => !Embebido && _sesion.Cuentas.Count == 1);
        SiguienteCommand = new ComandoDelegado(() => _ = MoverAsync(1), () => !Embebido && _sesion.Cuentas.Count == 1);
        RefrescarCommand = new ComandoDelegado(() => _ = RefrescarAsync());
        QuitarFiltrosCommand = new ComandoDelegado(() => _ = Ejecutar(() => _sesion.QuitarFiltrosAsync()), () => HayFiltros);
        VaciarRecientesCommand = new ComandoDelegado(VaciarRecientes, () => Recientes.Count > 0);
        QuitarRecienteCommand = new ComandoDelegado(p => { if (p is CuentaReciente r) QuitarReciente(r); });
        RellenarRecientesCommand = new ComandoDelegado(() => _ = RellenarRecientesAsync(), () => !Embebido && Recientes.Count == 0);
        Recientes.CollectionChanged += (_, _) => Avisar(nameof(MostrarRellenar));
        VistaCommand = new ComandoDelegado(p => { if (p is string s && Enum.TryParse<VistaMayor>(s, out var v)) CambiarVista(v); });
        AplicarEjerciciosCommand = new ComandoDelegado(() => _ = AplicarEjerciciosAsync());
        TodosLosEjerciciosCommand = new ComandoDelegado(() => { foreach (var e in Ejercicios) e.Marcado = true; _ = AplicarEjerciciosAsync(); });
        VerCuentaFijaCommand = new ComandoDelegado(p => _ = VerCuentasAsync(p is string c ? [c] : _cuentasFijas ?? []));
        NumerarFacturasCommand = new ComandoDelegado(() => NumerarFacturas?.Invoke(_sesion.Cuentas), () => PorQueNoNumerar is null);
        AbrirEnMayorCommand = new ComandoDelegado(() => AbrirEnMayor?.Invoke(_sesion.Cuentas), () => Embebido && _sesion.Cuentas.Count > 0);
        _comandoEstado = ElegirCuentaCommand;
        if (!Embebido) CargarRecientes();
    }

    /// <summary>
    /// Embebido en otra pantalla (ficha de terceros): en lugar de recientes, el panel con las subcuentas del tercero; sin selector. La
    /// contrapartida se navega dentro del embebido, sin añadirla al panel; «Abrir en el Mayor» lleva la vista a la pestaña del Mayor.
    /// </summary>
    public bool Embebido => _cuentasFijas is not null;
    public bool MostrarRecientes => !Embebido;

    /// <summary>
    /// «Numerar facturas…» de la cabecera (contabilidad/mayor 2026-12-10): abre la pantalla de numeración con las subcuentas 40, 41 y 43 de la vista.
    /// Lo fija el contenedor.
    /// </summary>
    public Action<IReadOnlyList<string>>? NumerarFacturas { get; set; }
    public ICommand NumerarFacturasCommand { get; }
    public string? PorQueNoNumerar =>
        NumerarFacturas is null ? "La numeración de facturas no está disponible en esta ventana"
        : !_sesion.Cuentas.Any(c => c.Length > 0 && (c.StartsWith("40") || c.StartsWith("41") || c.StartsWith("43") || "40".StartsWith(c) || "41".StartsWith(c) || "43".StartsWith(c)))
            ? "Solo se numeran las subcuentas de proveedores, acreedores y clientes (40, 41 y 43): elige alguna en el Mayor"
            : null;
    public string AyudaNumerar => PorQueNoNumerar ?? "Pone el número de la factura a los cobros y pagos sin número de las subcuentas 40, 41 y 43 de la vista cuando no hay duda; enseña antes lo que pone";

    /// <summary>Abre la pestaña del Mayor con unas cuentas (lo fija el contenedor; en el embebido, para salir de las cuentas del tercero).</summary>
    public Action<IReadOnlyList<string>>? AbrirEnMayor { get; set; }
    /// <summary>«Ver la factura» y «Ver la línea N43» del menú y de la ventana del asiento (contabilidad/asientos 2026-11-30).</summary>
    public Asientos.EnlacesOrigenAsiento? Enlaces { get; set; }

    /// <summary>Abre la pestaña del Mayor buscando unas facturas en todas las cuentas (embebido).</summary>
    public Action<IReadOnlyList<string>>? BuscarEnMayor { get; set; }

    /// <summary>
    /// Abre la pantalla de asiento manual con una cuenta y el importe (Debe − Haber) de la selección (contabilidad/plantillas-asiento, PR 2);
    /// lo fija el contenedor. Sin él, «Nuevo asiento manual…» sale desactivado.
    /// </summary>
    public Action<string?, decimal>? NuevoAsiento { get; set; }

    /// <summary>
    /// Abre el asistente de corrección con un apunte (y su cuenta) como origen, o solo con una subcuenta si la selección es de varias filas de una
    /// misma cuenta: las correcciones de asiento y de apunte necesitan el apunte; las de subcuenta, solo la cuenta.
    /// </summary>
    public Action<int?, string?>? AsistenteCorreccion { get; set; }

    /// <summary>Abre un asiento manual del ejercicio de trabajo para modificarlo.</summary>
    public Action<int>? ModificarAsiento { get; set; }

    /// <summary>Ejercicio de trabajo (el único en que se crean y cambian asientos desde el Mayor).</summary>
    public int EjercicioTrabajo => _ctx.EjercicioTrabajo;

    public SesionMayor Sesion => _sesion;

    /// <summary>Aviso breve en la barra de estado del contenedor.</summary>
    public void Aviso(string texto) => _avisar(texto);

    // ---------- comandos ----------
    public ICommand ElegirCuentaCommand { get; }
    public ICommand AnadirCuentaCommand { get; }
    public ICommand AnteriorCommand { get; }
    public ICommand SiguienteCommand { get; }
    public ICommand RefrescarCommand { get; }
    public ICommand QuitarFiltrosCommand { get; }
    public ICommand VaciarRecientesCommand { get; }
    public ICommand QuitarRecienteCommand { get; }
    /// <summary>«Rellenar con…»: con la lista vacía, la llena con las subcuentas que cumplen los criterios del selector.</summary>
    public ICommand RellenarRecientesCommand { get; }
    /// <summary>La lista de recientes está vacía: su primera línea es «Rellenar con…».</summary>
    public bool MostrarRellenar => !Embebido && Recientes.Count == 0;
    public ICommand VistaCommand { get; }
    public ICommand AplicarEjerciciosCommand { get; }
    public ICommand TodosLosEjerciciosCommand { get; }
    public ICommand VerCuentaFijaCommand { get; }
    public ICommand AbrirEnMayorCommand { get; }

    // ---------- estado ----------
    public EstadoVista Estado { get => _estado; private set => Fijar(ref _estado, value); }
    public string TituloEstado { get => _tituloEstado; private set => Fijar(ref _tituloEstado, value); }
    public string MensajeEstado { get => _mensajeEstado; private set => Fijar(ref _mensajeEstado, value); }
    public string? AccionEstado { get => _accionEstado; private set => Fijar(ref _accionEstado, value); }
    public ICommand? ComandoEstado { get => _comandoEstado; private set => Fijar(ref _comandoEstado, value); }
    public bool Ocupado { get => _ocupado; private set => Fijar(ref _ocupado, value); }

    public ObservableCollection<CuentaReciente> Recientes { get; } = [];
    public ObservableCollection<OpcionEjercicioVM> Ejercicios { get; } = [];
    public ObservableCollection<EtiquetaVM> Etiquetas { get; } = [];

    /// <summary>Subcuentas del tercero en el panel del Mayor embebido (se rellena al iniciar, con su nombre del catálogo y su papel).</summary>
    public ObservableCollection<CuentaTercero> CuentasFijas { get; } = [];

    /// <summary>Cuentas de la vista actual (el panel del embebido marca las que están en ella).</summary>
    public IReadOnlyList<string> CuentasVista => _sesion.Cuentas;

    public IReadOnlyList<FilaMayorVM> Filas { get => _filas; private set => Fijar(ref _filas, value); }

    public string Titulo => _sesion.Cuentas.Count switch
    {
        0 => "Mayor",
        1 => "Mayor " + _sesion.Cuentas[0],
        _ => $"Mayor combinado ({_sesion.Cuentas.Count})",
    };

    public string TextoCuenta => _sesion.Cuentas.Count switch
    {
        0 => "Elige una cuenta",
        1 => SelectorCuentasMayor.EsExacta(_sesion.Cuentas[0], _sesion.Catalogo)
            ? _sesion.Cuentas[0] + "  " + _sesion.Nombre(_sesion.Cuentas[0])
            : $"{_sesion.Cuentas[0]}…  {Formatos.Plural(_sesion.CuentasDeLaVista().Count, "subcuenta", "subcuentas")}",
        _ => string.Join(" + ", _sesion.Cuentas.Take(4)) + (_sesion.Cuentas.Count > 4 ? $" y {_sesion.Cuentas.Count - 4} más" : ""),
    };

    public string AyudaCuenta => _sesion.Cuentas.Count == 0
        ? CatalogoAtajos.Actual.ConTecla("Mayor.ElegirCuenta", "Elige la cuenta del mayor: un código, parte del nombre o un código corto para ver todas sus subcuentas")
        : "Cuentas de la vista: " + string.Join(" · ", _sesion.CuentasDeLaVista().Take(20).Select(c => c.Etiqueta)) + (CatalogoAtajos.Actual.Tecla("Mayor.ElegirCuenta") is { Length: > 0 } t ? $" · {t}: elegir otra" : " · clic: elegir otra");

    public string TextoEjercicios => _sesion.Elegidos.Count switch
    {
        0 => "Sin ejercicios",
        1 => "Ejercicio " + _sesion.Elegidos[0].Ejercicio,
        _ => "Ejercicios " + TextoAnios(_sesion.Elegidos.Select(e => e.Ejercicio).ToList()),
    };

    /// <summary>Años en tramos: «2018–2026», «2019, 2021–2023».</summary>
    internal static string TextoAnios(IReadOnlyList<int> anios)
    {
        var partes = new List<string>();
        for (var i = 0; i < anios.Count;)
        {
            var j = i;
            while (j + 1 < anios.Count && anios[j + 1] == anios[j] + 1) j++;
            partes.Add(j - i >= 2 ? $"{anios[i]}–{anios[j]}" : string.Join(", ", anios.Skip(i).Take(j - i + 1)));
            i = j + 1;
        }
        return string.Join(", ", partes);
    }

    public string TextoCerrados => string.Join(", ", _sesion.Elegidos.Where(e => e.Cerrado).Select(e => e.Ejercicio)) is { Length: > 0 } c
        ? (c.Contains(',') ? $"Los ejercicios {c} están cerrados: sus apuntes son de solo consulta." : $"El ejercicio {c} está cerrado: sus apuntes son de solo consulta.")
        : "";

    public string? Texto
    {
        get => _texto;
        set { if (Fijar(ref _texto, value)) { _sesion.FiltrarTexto(value); Refrescar(); } }
    }

    public VistaMayor Vista => _sesion.Vista;
    public bool EsNormal => Vista == VistaMayor.Normal;
    public bool EsCompacto => Vista == VistaMayor.Compacto;
    public bool EsSoloPendientes => Vista == VistaMayor.SoloPendientes;
    public bool EsAgrupar700 => Vista == VistaMayor.Agrupar700;
    public bool EsMensual => Vista == VistaMayor.Mensual;
    /// <summary>La vista Mensual ocupa el sitio de la tabla cuando hay apuntes; sin ellos (o cargando) se ve el estado de siempre.</summary>
    public bool MostrarMensual => EsMensual && Estado == EstadoVista.Contenido;
    public bool MostrarTabla => !MostrarMensual;
    /// <summary>Los filtros de filas (no punteados, texto) no se aplican a la vista Mensual, que siempre trabaja con todos los apuntes.</summary>
    public bool MostrarFiltros => !EsMensual;

    /// <summary>Vista «Mensual» (contabilidad/mayor/vista-mensual): se calcula al elegirla y tras cada carga.</summary>
    public MensualVM Mensual { get; } = new();
    private IReadOnlyDictionary<int, InfoApunteMensual>? _infoMensual;
    private bool _plataformaMensual;

    public bool HayFiltros => _sesion.Etiquetas.Count > 0 || !string.IsNullOrWhiteSpace(_texto);
    public string? AvisoParcial => _sesion.Resultado.AvisoParcial;
    public string TextoRecuento => _sesion.Vista is VistaMayor.Normal or VistaMayor.Mensual
        ? Formatos.Plural(_sesion.Resultado.NumeroApuntes, "apunte", "apuntes")
        : $"{Formatos.Plural(_sesion.Resultado.Filas.Count, "fila", "filas")} · {Formatos.Plural(_sesion.Resultado.NumeroApuntes, "apunte", "apuntes")}";
    public string TotalDebe => Formatos.Importe(_sesion.Resultado.TotalDebe);
    public string TotalHaber => Formatos.Importe(_sesion.Resultado.TotalHaber);
    public decimal Saldo => _sesion.Resultado.Saldo;
    public string TotalSaldo => Formatos.Saldo(Saldo);
    public string GrupoSaldo => ReglaSaldo.ClaveComun(_sesion.Resultado.Filas.Select(f => f.Cuenta)) ?? "0";
    public string AyudaSaldo => ReglaSaldo.Descripcion(Saldo) + (_sesion.Resultado.EsParcial ? " de lo que se ve (saldo parcial)" : " de todas las filas de la vista");
    public string TextoSeleccion { get => _textoSeleccion; private set => Fijar(ref _textoSeleccion, value); }
    public bool HayCerrados => _sesion.HayCerrados;

    /// <summary>Cabecera de la pantalla: sociedad y ejercicios.</summary>
    public string Subtitulo => $"{_ctx.RazonSocial} · ejercicio de trabajo {_ctx.EjercicioTrabajo}";

    // ---------- carga ----------

    /// <summary>Primera carga (al mostrarse la pantalla): ejercicios, selector y, si las hay, las cuentas iniciales.</summary>
    public async Task IniciarAsync(IReadOnlyList<string>? cuentas = null)
    {
        if (_iniciado)
        {
            if (cuentas is { Count: > 0 }) await VerCuentasAsync(cuentas);
            return;
        }
        _iniciado = true;
        await Ejecutar(async () =>
        {
            var guardados = Embebido ? null : _prefs.Leer<List<int>>(ClaveEjercicios);
            await _sesion.IniciarAsync(_ctx.EjercicioTrabajo, guardados);
            Ejercicios.Clear();
            foreach (var e in _sesion.Ejercicios.OrderByDescending(e => e.Ejercicio)) Ejercicios.Add(new OpcionEjercicioVM(e, _sesion.Elegidos.Contains(e)));
            var iniciales = cuentas is { Count: > 0 } ? cuentas : _cuentasFijas;
            if (iniciales is { Count: > 0 }) await _sesion.VerCuentasAsync(iniciales);
        });
        if (cuentas is { Count: > 0 } && !Embebido) foreach (var c in cuentas) RecordarReciente(c);
        CuentasFijas.Clear();
        foreach (var c in _cuentasFijas ?? []) CuentasFijas.Add(new CuentaTercero(c, _sesion.Nombre(c), _papeles.TryGetValue(c, out var p) ? p : ""));
        Avisar(nameof(CuentasVista));
    }

    public Task VerCuentasAsync(IReadOnlyList<string> cuentas)
    {
        if (!_iniciado) return IniciarAsync(cuentas);
        if (!Embebido) foreach (var c in cuentas) RecordarReciente(c);
        _texto = null;
        Avisar(nameof(Texto));
        return Ejecutar(() => _sesion.VerCuentasAsync(cuentas));
    }

    /// <summary>
    /// Muestra unas cuentas en unos ejercicios concretos (p. ej. desde las líneas N43, con los ejercicios filtrados allí). Los años que la
    /// sociedad no tiene se ignoran; si no queda ninguno, se mantienen los ejercicios elegidos. No cambia los ejercicios guardados del operador.
    /// </summary>
    public async Task VerCuentasAsync(IReadOnlyList<string> cuentas, IReadOnlyList<int>? anios)
    {
        if (!_iniciado) await IniciarAsync();
        var validos = (anios ?? []).Where(a => _sesion.Ejercicios.Any(e => e.Ejercicio == a)).Distinct().ToList();
        if (validos.Count > 0 && !validos.ToHashSet().SetEquals(_sesion.Elegidos.Select(e => e.Ejercicio)))
        {
            await Ejecutar(() => _sesion.ElegirEjerciciosAsync(validos));
            foreach (var e in Ejercicios) e.Marcado = _sesion.Elegidos.Contains(e.Ejercicio);
        }
        await VerCuentasAsync(cuentas);
    }

    /// <summary>Abre el asiento indicado en el diálogo del asiento (con enlace al Mayor de cada cuenta).</summary>
    public async Task VerAsientoAsync(int idAsiento)
    {
        try
        {
            var a = await _ctx.Fuente.AsientoAsync(idAsiento);
            if (a is null)
            {
                _dialogos.Error("El asiento ya no existe", $"El asiento {idAsiento} se ha borrado o regenerado. Actualiza la lista (F5) para ver cómo está ahora.");
                return;
            }
            await MostrarAsientoAsync(a);
        }
        catch (Exception ex)
        {
            _dialogos.MostrarErrores("No he podido abrir el asiento", [FallosLectura.Grabar(ex, "Mayor.AbrirAsiento", "No he podido leer el asiento para abrirlo.", "Vuelve a abrirlo en un momento. Si se repite, pulsa «Copiar» en este aviso y pásaselo a quien te da soporte.")]);
        }
    }

    /// <summary>
    /// La ventana del asiento; con <see cref="Enlaces"/>, con los botones «Ver la factura» y «Ver la línea N43» del asiento (desactivados
    /// con su motivo si no tiene), leídos en el momento.
    /// </summary>
    private async Task MostrarAsientoAsync(AsientoMayor a)
    {
        IReadOnlyList<Diario.CambioFichaDiario> cambios = [];
        if (_ctx.Motor is { } motor)
        {
            try { cambios = Diario.DiarioVM.AgruparHistorial(await motor.RegistroCambiosAsync(a.IdAsiento)); }
            catch (Exception ex) { cambios = [new(DateTime.Now, "", "No he podido leer el historial", FallosLectura.Leer(ex, "leer los cambios de este asiento", "F5"))]; }
        }
        if (Enlaces is not { } enlaces)
        {
            if (cambios.Count == 0) _dialogos.VerAsiento(a, c => _ = IrACuentaAsync(c));
            else _dialogos.VerAsiento(a, c => _ = IrACuentaAsync(c), [], cambios);
            return;
        }
        var botones = await enlaces.BotonesAsync(a.IdAsiento);
        _dialogos.VerAsiento(a, c => _ = IrACuentaAsync(c), botones, cambios);
    }

    /// <summary>Busca facturas en todas las cuentas; en el embebido, en una pestaña del Mayor.</summary>
    public Task BuscarFacturasAsync(IReadOnlyList<string> documentos)
    {
        if (Embebido && BuscarEnMayor is { } b) { b(documentos); return Task.CompletedTask; }
        return Ejecutar(() => _sesion.BuscarFacturasAsync(documentos));
    }

    public void FiltrarFacturas(IReadOnlyList<string> documentos)
    {
        _sesion.FiltrarFacturas(documentos);
        Refrescar();
    }

    public void CambiarVista(VistaMayor v)
    {
        _sesion.CambiarVista(v);
        // La vista Mensual lee además qué apuntes son del banco y la fecha de cada factura.
        if (v == VistaMayor.Mensual && _sesion.Cuentas.Count > 0) _ = Ejecutar(() => Task.CompletedTask);
        else Refrescar();
    }

    /// <summary>Lee lo que la vista Mensual necesita además de los apuntes (solo con la vista elegida y una sola subcuenta 40, 41 o 43).</summary>
    private async Task CargarInfoMensualAsync()
    {
        _infoMensual = null;
        _plataformaMensual = false;
        if (!EsMensual || _ctx.Numeracion is null || _sesion.Elegidos.Count == 0) return;
        var cuentas = _sesion.Datos.Apuntes.Select(a => a.Cuenta).Distinct().ToList();
        if (cuentas.Count != 1) return;
        var leido = await _ctx.Numeracion.LeerAsync(_ctx.IdSociedad, _sesion.Elegidos.Max(e => e.Ejercicio), [cuentas[0]]);
        (_infoMensual, _plataformaMensual) = CalculadoraMensual.InfoDe(leido, cuentas[0]);
    }

    private void RefrescarMensual()
    {
        if (!EsMensual) return;
        var cuenta = _sesion.Datos.Apuntes.Select(a => a.Cuenta).FirstOrDefault() ?? "";
        Mensual.Poner(CalculadoraMensual.Calcular(_sesion.Datos, _sesion.Elegidos, _infoMensual, _plataformaMensual), _sesion.Nombre(cuenta) is { Length: > 0 } n ? n : cuenta);
    }

    /// <summary>
    /// «Asignar a un mes»: pone a los apuntes el número de la factura de ese mes, como «Asignar número de factura…» (queda marcado como
    /// puesto a mano y en el historial del apunte).
    /// </summary>
    public async Task AsignarAMesAsync(IReadOnlyList<ApunteMayor> apuntes, DateTime mes, string numero)
    {
        if (!PuedeEscribir || apuntes.Count == 0) return;
        var ids = apuntes.Select(a => a.IdApunte).Distinct().ToList();
        var nombre = CalculadoraMensual.NombreMes(mes);
        if (await Escribir("No he podido asignar el movimiento al mes", () => _ctx.Motor!.AsignarNumeroDocumentoAsync(ids, numero, _ctx.Actor!, $"Vista mensual del Mayor: asignado a {nombre}"), catalogo: false))
            _avisar($"{Formatos.Plural(ids.Count, "movimiento asignado", "movimientos asignados")} a {nombre} (factura {numero}).");
    }

    /// <summary>«Quitar del mes»: deja los apuntes sin número de factura; pasan a los movimientos sin mes.</summary>
    public async Task QuitarDelMesAsync(IReadOnlyList<ApunteMayor> apuntes, DateTime mes)
    {
        if (!PuedeEscribir || apuntes.Count == 0) return;
        var ids = apuntes.Select(a => a.IdApunte).Distinct().ToList();
        var nombre = CalculadoraMensual.NombreMes(mes);
        if (await Escribir("No he podido quitar el movimiento del mes", () => _ctx.Motor!.AsignarNumeroDocumentoAsync(ids, "", _ctx.Actor!, $"Vista mensual del Mayor: quitado de {nombre}"), catalogo: false))
            _avisar($"{Formatos.Plural(ids.Count, "movimiento quitado", "movimientos quitados")} de {nombre}: ahora {(ids.Count == 1 ? "está" : "están")} en «Movimientos sin mes».");
    }

    /// <summary>De la vista Mensual a la Normal, con las filas de unas facturas.</summary>
    public void VerEnNormal(IReadOnlyList<string> facturas)
    {
        _sesion.CambiarVista(VistaMayor.Normal);
        if (facturas.Count > 0) _sesion.FiltrarFacturas(facturas);
        Refrescar();
    }

    public void Quitar(IEnumerable<FilaMayorVM> filas)
    {
        var claves = filas.Select(f => f.Fila.Clave).ToList();
        if (claves.Count == 0) return;
        _sesion.Quitar(claves);
        Refrescar();
        _avisar($"{Formatos.Plural(claves.Count, "fila quitada", "filas quitadas")} de la vista (no se borra nada). Quita la etiqueta para volver a verlas.");
    }

    public Task RefrescarAsync()
    {
        _releerOrigenes = true;
        return Ejecutar(async () => await _sesion.ElegirEjerciciosAsync(_sesion.Elegidos.Select(e => e.Ejercicio).ToList()));
    }

    /// <summary>
    /// Si la próxima carga vuelve a leer el origen de los asientos (las opciones «Ver la factura», «Ir a la línea N43»…): al abrir, con F5 y
    /// tras un cambio hecho desde el Mayor, pero no al cambiar de subcuenta, de ejercicios o de filtros, porque esa lectura es de toda la BD
    /// (datos/persistencia/lecturas-pantallas-red 2026-12-23). Lo contabilizado en otra pantalla aparece con F5, como ya dicen las opciones.
    /// </summary>
    private bool _releerOrigenes = true;

    private async Task AplicarEjerciciosAsync()
    {
        var anios = Ejercicios.Where(e => e.Marcado).Select(e => e.Ejercicio.Ejercicio).ToList();
        if (anios.Count == 0)
        {
            foreach (var e in Ejercicios) e.Marcado = _sesion.Elegidos.Contains(e.Ejercicio);
            _avisar("Marca al menos un ejercicio: el Mayor necesita uno para mostrar apuntes.");
            return;
        }
        if (anios.ToHashSet().SetEquals(_sesion.Elegidos.Select(e => e.Ejercicio))) return;
        if (!Embebido) _prefs.Guardar(ClaveEjercicios, anios);
        await Ejecutar(() => _sesion.ElegirEjerciciosAsync(anios));
    }

    /// <summary>Ejecuta una carga con el estado de carga y, si falla, el de error con «Reintentar».</summary>
    private async Task Ejecutar(Func<Task> trabajo)
    {
        Ocupado = true;
        if (_sesion.Resultado.Filas.Count == 0)
        {
            Estado = EstadoVista.Cargando;
            TituloEstado = "Cargando el mayor…";
            MensajeEstado = "Leo los apuntes de las cuentas y de los ejercicios elegidos.";
            AccionEstado = null;
        }
        try
        {
            await trabajo();
            ActualizarSaldosRecientes();
            await CargarInfoMensualAsync();
            if (Enlaces is { } enlaces && _releerOrigenes)
            {
                _releerOrigenes = false;
                await enlaces.ActualizarAsync();
            }
            Refrescar();
        }
        catch (Exception ex)
        {
            Estado = EstadoVista.Error;
            TituloEstado = "No he podido cargar el mayor";
            MensajeEstado = FallosLectura.Leer(ex, "leer los apuntes del mayor", "Reintentar");
            AccionEstado = "Reintentar";
            ComandoEstado = new ComandoDelegado(() => _ = Ejecutar(() => _sesion.CargarAsync()));
        }
        finally { Ocupado = false; }
    }

    /// <summary>Pasa el resultado de la sesión a la pantalla.</summary>
    private void Refrescar()
    {
        var r = _sesion.Resultado;
        var cerrados = _sesion.Elegidos.Where(e => e.Cerrado).Select(e => e.Ejercicio).ToHashSet();
        Filas = r.Filas.Select(f => new FilaMayorVM(f, CabeceraDe(f.Ejercicio, cerrados.Contains(f.Ejercicio))) { NombreDe = _sesion.Nombre }).ToList();
        Etiquetas.Clear();
        foreach (var e in _sesion.Etiquetas)
        {
            var tipo = e.Tipo;
            Etiquetas.Add(new EtiquetaVM(e, new ComandoDelegado(() => _ = Ejecutar(() => _sesion.QuitarEtiquetaAsync(tipo)))));
        }
        if (_sesion.Cuentas.Count == 0 && _sesion.Busqueda is null)
        {
            Estado = EstadoVista.Vacio;
            TituloEstado = Embebido ? "Este tercero no tiene cuentas contables" : "Elige una cuenta";
            MensajeEstado = Embebido
                ? "Asígnale sus subcuentas en la pestaña Roles (cliente, proveedor, acreedor, empleado, socio…) y aquí verás su mayor."
                : $"Escribe un código o parte del nombre en el selector de cuentas ({CatalogoAtajos.Actual.Tecla("Mayor.ElegirCuenta")}), o elige una de tus recientes. Un código corto, como 572, muestra todas sus subcuentas juntas.";
            AccionEstado = Embebido ? null : "Elegir cuenta…";
            ComandoEstado = ElegirCuentaCommand;
        }
        else if (r.Filas.Count == 0 && (HayFiltros || r.Ocultas > 0))
        {
            Estado = EstadoVista.Vacio;
            TituloEstado = _sesion.Vista == VistaMayor.SoloPendientes && !HayFiltros ? "No hay facturas pendientes" : "Ningún apunte cumple los filtros";
            MensajeEstado = _sesion.Vista == VistaMayor.SoloPendientes && !HayFiltros
                ? "Todas las facturas de la vista netean a cero (±0,05 €). Cambia a la vista Normal o Compacto para verlas."
                : "Hay apuntes en las cuentas de la vista, pero los filtros los ocultan todos. Revisa las etiquetas o quítalas.";
            AccionEstado = _sesion.Vista == VistaMayor.SoloPendientes && !HayFiltros ? "Ver la vista Normal" : "Quitar filtros";
            ComandoEstado = _sesion.Vista == VistaMayor.SoloPendientes && !HayFiltros ? new ComandoDelegado(() => CambiarVista(VistaMayor.Normal)) : QuitarFiltrosCommand;
        }
        else if (r.Filas.Count == 0)
        {
            Estado = EstadoVista.Vacio;
            TituloEstado = _sesion.Busqueda is { } b ? $"La factura {string.Join(", ", b)} no tiene apuntes" : $"Sin apuntes en {TextoEjercicios.ToLowerInvariant()}";
            MensajeEstado = _sesion.Busqueda is not null
                ? "No hay ningún apunte con ese número de factura (con o sin «F») en los ejercicios elegidos. Elige más ejercicios o quita la búsqueda."
                : "La cuenta no tiene movimientos en los ejercicios elegidos (los asientos de cierre no se muestran). Elige más ejercicios para ver su historia.";
            AccionEstado = Ejercicios.All(e => e.Marcado) ? null : "Ver todos los ejercicios";
            ComandoEstado = TodosLosEjerciciosCommand;
        }
        else Estado = EstadoVista.Contenido;
        RefrescarMensual();
        TextoSeleccion = "";
        Avisar(nameof(Titulo), nameof(TextoCuenta), nameof(AyudaCuenta), nameof(TextoEjercicios), nameof(TextoCerrados), nameof(HayCerrados),
            nameof(Vista), nameof(EsNormal), nameof(EsCompacto), nameof(EsSoloPendientes), nameof(EsAgrupar700), nameof(EsMensual), nameof(MostrarMensual), nameof(MostrarTabla), nameof(MostrarFiltros), nameof(HayFiltros), nameof(AvisoParcial),
            nameof(TextoRecuento), nameof(TotalDebe), nameof(TotalHaber), nameof(Saldo), nameof(TotalSaldo), nameof(GrupoSaldo), nameof(AyudaSaldo), nameof(CuentasVista), nameof(AyudaNumerar),
            nameof(TextoCuadre), nameof(AyudaCuadre), nameof(ColorCuadre), nameof(PuedeEditarCuadre), nameof(SoloNoPunteados));
        CommandManager.InvalidateRequerySuggested();
    }

    private static string CabeceraDe(int ejercicio, bool cerrado) => cerrado ? $"Ejercicio {ejercicio} · cerrado, solo consulta" : $"Ejercicio {ejercicio}";

    /// <summary>Total de la selección, en vivo.</summary>
    public void Seleccion(IReadOnlyCollection<FilaMayorVM> filas)
    {
        if (filas.Count == 0) { TextoSeleccion = ""; return; }
        var d = filas.Sum(f => f.Debe);
        var h = filas.Sum(f => f.Haber);
        TextoSeleccion = $"{Formatos.Plural(filas.Count, "fila seleccionada", "filas seleccionadas")} · debe {Formatos.Importe(d)} · haber {Formatos.Importe(h)} · diferencia {Formatos.Importe(d - h)}";
    }

    // ---------- selector y navegación ----------

    public SelectorCuentasVM NuevoSelector() => new(_sesion.Catalogo, _filtroSelector, TextoEjercicios);

    /// <summary>
    /// El selector con los saldos y apuntes leídos de nuevo (contabilidad/mayor 2026-12-20): lo grabado en otra pestaña desde que se abrió el
    /// Mayor (p. ej. una línea N43 contabilizada) se ve en el selector y en el saldo de las recientes.
    /// </summary>
    private async Task<SelectorCuentasVM> SelectorAlDiaAsync()
    {
        if (!_iniciado) await IniciarAsync();
        else
        {
            try
            {
                await _sesion.RefrescarCatalogoAsync();
                ActualizarSaldosRecientes();
            }
            catch (Exception ex)
            {
                _avisar(FallosLectura.Leer(ex, "volver a leer los saldos del selector (enseña los de la última lectura)", "F5"));
            }
        }
        return NuevoSelector();
    }

    private async Task ElegirCuentaAsync(bool anadir)
    {
        var selector = await SelectorAlDiaAsync();
        var codigo = _dialogos.ElegirCuenta(selector, anadir ? "Añadir una cuenta a la vista" : "Elegir la cuenta");
        _filtroSelector = selector.Filtro;
        if (codigo is null) return;
        await VerCuentasAsync(anadir ? _sesion.Cuentas.Append(codigo).ToList() : [codigo]);
    }

    /// <summary>Cuenta anterior o siguiente de la lista del selector (con sus filtros), hasta la primera y la última.</summary>
    private async Task MoverAsync(int sentido)
    {
        var lista = SelectorCuentasMayor.Filtrar(_sesion.Catalogo, _filtroSelector);
        if (lista.Count == 0 || _sesion.Cuentas.Count != 1) return;
        var actual = _sesion.Cuentas[0];
        var i = -1;
        for (var k = 0; k < lista.Count; k++) if (lista[k].Codigo == actual) { i = k; break; }
        int destino;
        if (i >= 0) destino = i + sentido;
        else
        {
            // La actual no está en la lista (un código corto, o filtrada): la vecina por código.
            destino = sentido > 0 ? lista.ToList().FindIndex(c => string.CompareOrdinal(c.Codigo, actual) > 0) : lista.ToList().FindLastIndex(c => string.CompareOrdinal(c.Codigo, actual) < 0);
        }
        if (destino < 0 || destino >= lista.Count)
        {
            _avisar(sentido > 0 ? "Ya estás en la última cuenta de la lista del selector." : "Ya estás en la primera cuenta de la lista del selector.");
            return;
        }
        await VerCuentasAsync([lista[destino].Codigo]);
    }

    /// <summary>
    /// Ir a una cuenta (contrapartida): se carga en esta misma vista, también en el embebido (se navega entre mayores sin salir de la
    /// ficha del tercero; la cuenta no entra en su panel).
    /// </summary>
    public Task IrACuentaAsync(string cuenta) => VerCuentasAsync([cuenta]);

    // ---------- recientes ----------

    private void CargarRecientes()
    {
        Recientes.Clear();
        foreach (var r in _prefs.Leer<List<CuentaReciente>>(ClaveRecientes) ?? []) Recientes.Add(r);
    }

    private void GuardarRecientes()
    {
        if (Recientes.Count == 0) _prefs.Borrar(ClaveRecientes); else _prefs.Guardar(ClaveRecientes, Recientes.ToList());
    }

    private void RecordarReciente(string codigo)
    {
        var existente = Recientes.FirstOrDefault(r => r.Codigo == codigo);
        var nombre = _sesion.Nombre(codigo);
        if (nombre.Length == 0 && !SelectorCuentasMayor.EsExacta(codigo, _sesion.Catalogo)) nombre = "Todas las que empiezan por " + codigo;
        var larga = Recientes.Count > MaximoRecientes;
        if (existente is not null) Recientes.Remove(existente);
        Recientes.Insert(0, new CuentaReciente(codigo, nombre.Length > 0 ? nombre : existente?.Nombre ?? "") { Saldo = SaldoDe(codigo) });
        var tope = larga ? SelectorCuentasVM.MaximoRelleno : MaximoRecientes;
        while (Recientes.Count > tope) Recientes.RemoveAt(Recientes.Count - 1);
        GuardarRecientes();
    }

    /// <summary>
    /// Saldo de una reciente en los ejercicios elegidos, con la apertura (la columna Saldo del selector): el de la cuenta del catálogo o, si es
    /// un código corto que no está en el plan, la suma de sus subcuentas. Null antes de la primera carga.
    /// </summary>
    private decimal? SaldoDe(string codigo)
    {
        if (_sesion.Catalogo.Count == 0) return null;
        if (_sesion.Catalogo.FirstOrDefault(c => c.Codigo == codigo) is { } c) return c.Saldo;
        var subcuentas = _sesion.Catalogo.Where(x => x.EsSubcuenta && x.Codigo.StartsWith(codigo, StringComparison.Ordinal)).ToList();
        return subcuentas.Count > 0 ? subcuentas.Sum(x => x.Saldo) : 0m;
    }

    /// <summary>Recalcula el saldo de cada reciente tras cada carga (cambian los ejercicios o los apuntes).</summary>
    private void ActualizarSaldosRecientes()
    {
        if (Embebido || Recientes.Count == 0 || _sesion.Catalogo.Count == 0) return;
        var catalogo = _sesion.Catalogo.GroupBy(c => c.Codigo, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First().Saldo, StringComparer.Ordinal);
        foreach (var r in Recientes) r.Saldo = catalogo.TryGetValue(r.Codigo, out var s) ? s : SaldoDe(r.Codigo);
    }

    /// <summary>
    /// «Rellenar con…» (contabilidad/mayor 2026-12-11): con la lista vacía, el selector de cuentas con sus filtros elige las subcuentas que la llenan
    /// (por código, sin las de grupo, hasta 500), para revisarlas una a una (p. ej. los proveedores con saldo).
    /// </summary>
    public async Task RellenarRecientesAsync()
    {
        if (Embebido || Recientes.Count > 0) return;
        var selector = await SelectorAlDiaAsync();
        var codigos = _dialogos.ElegirCuentasParaRellenar(selector, "Rellenar las recientes");
        _filtroSelector = selector.Filtro;
        if (codigos is not { Count: > 0 }) return;
        Recientes.Clear();
        foreach (var c in codigos.Take(SelectorCuentasVM.MaximoRelleno)) Recientes.Add(new CuentaReciente(c, _sesion.Nombre(c)) { Saldo = SaldoDe(c) });
        GuardarRecientes();
        var total = selector.TotalSubcuentasRelleno;
        _avisar($"Recientes rellenadas con {Formatos.Plural(Recientes.Count, "subcuenta", "subcuentas")}" +
                (total > Recientes.Count ? $" de las {total} que cumplen los criterios: solo caben {SelectorCuentasVM.MaximoRelleno}." : ". Clic en cada una para revisarla; Supr la quita de la lista."));
    }

    /// <summary>
    /// «Mayor de todas las subcuentas» de un aviso de Inicio (pantalla-de-inicio 2026-12-16): vacía las recientes y las rellena con esas
    /// subcuentas (por código, sin repetir, hasta 500), y enseña la primera, para repasarlas una a una. <paramref name="origen"/> es el
    /// aviso (o «los N avisos») del que vienen, para el mensaje.
    /// </summary>
    public async Task SustituirRecientesAsync(IReadOnlyList<string> cuentas, string origen)
    {
        if (Embebido) return;
        var codigos = cuentas.Select(c => c.Trim()).Where(c => c.Length > 0).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        if (codigos.Count == 0) return;
        if (!_iniciado) await IniciarAsync();
        var lista = codigos.Take(SelectorCuentasVM.MaximoRelleno).ToList();
        Recientes.Clear();
        foreach (var c in lista)
        {
            var nombre = _sesion.Nombre(c);
            if (nombre.Length == 0 && !SelectorCuentasMayor.EsExacta(c, _sesion.Catalogo)) nombre = "Todas las que empiezan por " + c;
            Recientes.Add(new CuentaReciente(c, nombre) { Saldo = SaldoDe(c) });
        }
        GuardarRecientes();
        await VerSeleccionAsync([lista[0]]);
        _avisar($"Recientes sustituidas por {Formatos.Plural(lista.Count, "subcuenta", "subcuentas")} de {origen}" +
                (codigos.Count > lista.Count ? $" (de {codigos.Count}: solo caben {SelectorCuentasVM.MaximoRelleno})." : ".") +
                " Clic en cada una para repasarla; Supr la quita de la lista.");
    }

    /// <summary>Clic en recientes: las seleccionadas forman la vista (una, o varias = mayor combinado).</summary>
    public Task VerRecientesAsync(IReadOnlyList<CuentaReciente> seleccionadas) => VerSeleccionAsync(seleccionadas.Select(r => r.Codigo).ToList());

    /// <summary>Clic en el panel de subcuentas del tercero (embebido): las seleccionadas forman la vista (varias = mayor fusionado).</summary>
    public Task VerCuentasTerceroAsync(IReadOnlyList<CuentaTercero> seleccionadas) => VerSeleccionAsync(seleccionadas.Select(r => r.Codigo).ToList());

    private Task VerSeleccionAsync(List<string> codigos)
    {
        if (codigos.Count == 0) return Task.CompletedTask;
        if (codigos.SequenceEqual(_sesion.Cuentas)) return Task.CompletedTask;
        _texto = null;
        Avisar(nameof(Texto));
        return Ejecutar(() => _sesion.VerCuentasAsync(codigos));
    }

    public void QuitarReciente(CuentaReciente r)
    {
        Recientes.Remove(r);
        GuardarRecientes();
    }

    private void VaciarRecientes()
    {
        Recientes.Clear();
        GuardarRecientes();
        _avisar("Lista de recientes vaciada. La vista actual sigue abierta.");
    }

    // ---------- acciones de fila ----------

    public async Task VerAsientoAsync(FilaMayorVM fila)
    {
        try
        {
            var a = await _ctx.Fuente.AsientoAsync(fila.Fila.IdAsiento);
            if (a is null)
            {
                _dialogos.Error("El asiento ya no existe", $"El asiento {fila.Fila.IdAsiento} se ha borrado o regenerado desde que cargaste el mayor. Actualiza la vista (F5) para verlo como está ahora.");
                return;
            }
            await MostrarAsientoAsync(a);
        }
        catch (Exception ex)
        {
            _dialogos.MostrarErrores("No he podido abrir el asiento", [FallosLectura.Grabar(ex, "Mayor.AbrirAsiento", "No he podido leer el asiento para abrirlo.", "Vuelve a abrirlo en un momento. Si se repite, pulsa «Copiar» en este aviso y pásaselo a quien te da soporte.")]);
        }
    }

    public async Task VerHistorialAsync(FilaMayorVM fila)
    {
        try
        {
            var cambios = await _ctx.Fuente.HistorialAsync(fila.Fila.IdAsiento, fila.Fila.IdsApunte[0], fila.Fila.Orden);
            _dialogos.VerHistorial(fila.Fila, cambios);
        }
        catch (Exception ex)
        {
            _dialogos.MostrarErrores("No he podido leer el historial", [FallosLectura.Grabar(ex, "Mayor.Historial", "No he podido leer los cambios de este apunte.", "Vuelve a pedir el historial en un momento. Si se repite, pulsa «Copiar» en este aviso y pásaselo a quien te da soporte.")]);
        }
    }

    // ---------- acciones que cambian apuntes (por el motor de asientos) y cuadre ----------

    /// <summary>Hay motor y operador: las acciones de punteo, numeración, concepto, cuenta y cuadre están disponibles.</summary>
    public bool PuedeEscribir => _ctx.Motor is not null && _ctx.Actor is not null;
    public string PorQueSoloConsulta => "Este Mayor es de solo consulta: se ha abierto sin el motor de asientos.";

    /// <summary>«Solo no punteados»: oculta las filas punteadas.</summary>
    public bool SoloNoPunteados
    {
        get => _sesion.SoloNoPunteados;
        set { if (value != _sesion.SoloNoPunteados) { _sesion.FiltrarNoPunteados(value); Avisar(nameof(SoloNoPunteados)); Refrescar(); } }
    }

    private static IReadOnlyList<int> Apuntes(IEnumerable<FilaMayorVM> filas) => filas.SelectMany(f => f.Fila.IdsApunte).Distinct().ToList();

    /// <summary>Puntea (o despuntea) los apuntes de las filas; también en automáticos y en ejercicios cerrados.</summary>
    public async Task PuntearAsync(IReadOnlyList<FilaMayorVM> filas, bool punteado)
    {
        if (!PuedeEscribir || filas.Count == 0) return;
        var ids = Apuntes(filas);
        if (await Escribir(punteado ? "No he podido puntear" : "No he podido quitar el punteo", () => _ctx.Motor!.PuntearApuntesAsync(ids, punteado, _ctx.Actor!), catalogo: false,
                recargar: false))
        {
            // El punteo no cambia importes: se aplica sobre lo ya leído, sin volver a cargar la vista.
            _sesion.AplicarPunteo(ids, punteado);
            Refrescar();
            _avisar($"{Formatos.Plural(ids.Count, "apunte", "apuntes")} {(punteado ? "punteado" : "sin puntear")}{(ids.Count == 1 ? "" : "s")}.");
        }
    }

    /// <summary>Pone el número de factura a los apuntes de las filas (también en automáticos y cerrados; se conserva al regenerar el lote).</summary>
    public async Task AsignarNumeroAsync(IReadOnlyList<FilaMayorVM> filas)
    {
        if (!PuedeEscribir || filas.Count == 0) return;
        var ids = Apuntes(filas);
        // Si solo una fila tiene número, ese número pasa a las demás sin preguntar (propietario, 2026-11-12).
        var conNumero = filas.Where(f => !string.IsNullOrWhiteSpace(f.Fila.Documento)).ToList();
        var numeros = conNumero.Select(f => f.Fila.Documento!.Trim()).Distinct(StringComparer.Ordinal).ToList();
        if (filas.Count > 1 && conNumero.Count == 1)
        {
            var origen = conNumero[0];
            var motivoCopia = $"Mismo número que el apunte {origen.Fila.Orden} del asiento {origen.Fila.IdAsiento}";
            if (await Escribir("No he podido poner el número de factura", () => _ctx.Motor!.AsignarNumeroDocumentoAsync(ids, numeros[0], _ctx.Actor!, motivoCopia), catalogo: false))
                _avisar($"Factura {numeros[0]} en {Formatos.Plural(ids.Count, "apunte", "apuntes")}.");
            return;
        }
        var propuesto = numeros.FirstOrDefault(n => !n.StartsWith("0000", StringComparison.Ordinal));
        var actuales = filas.Select(f => f.Fila.Documento?.Trim() ?? "").Distinct().ToList();
        var asientos = filas.SelectMany(f => f.Fila.IdsAsiento).Distinct().Count();
        var explicacion = $"Pondrás este número de factura en {Formatos.Plural(ids.Count, "apunte", "apuntes")} de {Formatos.Plural(asientos, "asiento", "asientos")}" +
                          (actuales.Count > 1 ? $", que ahora tienen {actuales.Count} números distintos." : actuales[0].Length > 0 ? $", que ahora tienen el {actuales[0]}." : ", que ahora no tienen número.") +
                          " Así se agrupan con su factura en las vistas Compacto y Solo pendientes. En los asientos automáticos también se puede, y se conserva si se regenera el asiento.";
        if (_dialogos.PedirTexto("Asignar número de factura", explicacion, "Número de factura", propuesto, 100, pideMotivo: true, valorObligatorio: false) is not { } r) return;
        if (await Escribir("No he podido poner el número de factura", () => _ctx.Motor!.AsignarNumeroDocumentoAsync(ids, r.Valor, _ctx.Actor!, r.Motivo), catalogo: false))
            _avisar(r.Valor.Length == 0 ? $"Número de factura quitado de {Formatos.Plural(ids.Count, "apunte", "apuntes")}." : $"Factura {r.Valor} en {Formatos.Plural(ids.Count, "apunte", "apuntes")}.");
    }

    /// <summary>Cambia el concepto de los apuntes de las filas, también de asientos automáticos (contabilidad/diario 2026-11-14 21:50); nunca en un ejercicio cerrado.</summary>
    public async Task CambiarConceptoAsync(IReadOnlyList<FilaMayorVM> filas)
    {
        if (!PuedeEscribir || filas.Count == 0) return;
        var ids = Apuntes(filas);
        var actuales = filas.Select(f => f.Fila.Concepto).Distinct().ToList();
        if (_dialogos.PedirTexto("Cambiar el concepto", $"Nuevo concepto para {Formatos.Plural(ids.Count, "apunte", "apuntes")}. Vacío: el apunte usará el concepto de su asiento.",
                "Concepto", actuales.Count == 1 ? actuales[0] : null, 255, pideMotivo: true, valorObligatorio: false) is not { } r) return;
        if (await Escribir("No he podido cambiar el concepto", () => _ctx.Motor!.CambiarConceptoApuntesAsync(ids, r.Valor, _ctx.Actor!, r.Motivo), catalogo: false))
            _avisar($"Concepto cambiado en {Formatos.Plural(ids.Count, "apunte", "apuntes")}.");
    }

    /// <summary>Si hay centros de coste para «Asignar centro de coste…».</summary>
    public bool PuedeAsignarCentro => PuedeEscribir && _ctx.Centros is not null;

    /// <summary>
    /// «Asignar centro de coste…» (contabilidad/mayor 2026-12-16 20:41): pone o quita el centro de los apuntes de las filas (en las vistas
    /// agrupadas, de todos los apuntes de la fila), también de automáticos y de trimestres cerrados; nunca en un ejercicio cerrado. En el asiento
    /// de una factura el motor solo admite un centro de la misma actividad de IVA.
    /// </summary>
    public async Task AsignarCentroAsync(IReadOnlyList<FilaMayorVM> filas)
    {
        if (!PuedeAsignarCentro || filas.Count == 0) return;
        var ids = Apuntes(filas);
        IReadOnlyList<Diario.CentroDiario> centros;
        try
        {
            centros = [new Diario.CentroDiario(null), .. (await _ctx.Centros!.ListarAsync(_ctx.IdSociedad))
                .Where(c => c.EstaActivo && c.EsImputable).OrderBy(c => c.RutaJerarquica, StringComparer.Ordinal).Select(c => new Diario.CentroDiario(c))];
        }
        catch (Exception ex)
        {
            _dialogos.MostrarErrores("No he podido leer los centros de coste", [FallosLectura.Grabar(ex, "Mayor.Centros", "No he podido leer los centros de coste de la sociedad.",
                "Vuelve a intentarlo en un momento. Si se repite, pulsa «Copiar» en este aviso y pásaselo a quien te da soporte.")]);
            return;
        }
        if (_dialogos.ElegirCentro(centros, Diario.DiarioVM.TextoCentro(ids.Count, "apunte de la selección", "apuntes de la selección")) is not { } r) return;
        if (await Escribir("No he podido asignar el centro de coste",
                () => _ctx.Motor!.CambiarDatosApuntesAsync(ids, new ProConta.Contabilidad.Asientos.CambioDatosApunte { CambiaCentro = true, IdCentroCoste = r.Centro.Id }, _ctx.Actor!, r.Motivo),
                catalogo: false))
            _avisar($"Centro de coste «{r.Centro.Texto}» en {Formatos.Plural(ids.Count, "apunte", "apuntes")}.");
    }

    /// <summary>
    /// «Cambiar la subcuenta…» (contabilidad/mayor 2026-11-28 20:30): primero se elige qué lado de las filas cambia, la cuenta del Mayor o
    /// la contrapartida (solo las filas con una contrapartida única), y después la subcuenta nueva y el motivo. En los asientos automáticos
    /// el motor no deja cambiar los apuntes de la 572 ni, en las facturas, las líneas de IVA, y marca el asiento como modificado a mano.
    /// </summary>
    public async Task CambiarCuentaAsync(IReadOnlyList<FilaMayorVM> filas)
    {
        if (!PuedeEscribir || filas.Count == 0) return;
        var lados = LadosCambioSubcuenta.De(filas.Select(f => f.Fila).ToList());
        if (_dialogos.ElegirLadoSubcuenta("Cambiar la subcuenta", lados) is not { } lado) return;
        if (lado == LadoCambioSubcuenta.Mayor)
            await CambiarCuentaDe(filas, f => f.Fila.IdsApunte, "Cambiar la subcuenta", "la subcuenta");
        else
            await CambiarCuentaDe(filas.Where(f => f.Fila.IdsApunteContrapartida.Count > 0).ToList(), f => f.Fila.IdsApunteContrapartida, "Cambiar la contrapartida", "la contrapartida");
    }

    private async Task CambiarCuentaDe(IReadOnlyList<FilaMayorVM> filas, Func<FilaMayorVM, IReadOnlyList<int>> ids, string titulo, string que)
    {
        if (!PuedeEscribir || filas.Count == 0) return;
        var porEjercicio = filas.GroupBy(f => _sesion.Elegidos.First(e => e.IdSociedadEjercicio == f.Fila.IdSociedadEjercicio))
            .Select(g => (Ejercicio: g.Key, Ids: g.SelectMany(ids).Distinct().ToList())).Where(x => x.Ids.Count > 0).ToList();
        if (porEjercicio.Count == 0) { _dialogos.Error($"No se puede cambiar {que}", "La fila no tiene una contrapartida única: ábrela con «Ver asiento» y cambia la línea que quieras desde el diario."); return; }
        var selector = NuevoSelector();
        selector.SoloSubcuentas = true;
        var codigo = _dialogos.ElegirCuenta(selector, $"{titulo}: elige la subcuenta nueva");
        if (codigo is null) return;
        if (!SelectorCuentasMayor.EsExacta(codigo, _sesion.Catalogo)) { _dialogos.Error("Elige una subcuenta", $"{codigo} es un código de grupo: los apuntes van siempre a una subcuenta que admite apuntes."); return; }
        var n = porEjercicio.Sum(x => x.Ids.Count);
        var motivo = _dialogos.PedirMotivo(titulo, $"Pasarás {Formatos.Plural(n, "apunte", "apuntes")} a la cuenta {codigo} {_sesion.Nombre(codigo)}. El cambio queda en el historial del apunte con su motivo." +
            (filas.Any(f => f.Fila.EsAutomatico) ? " Hay apuntes de asientos automáticos: la factura o la línea del banco de origen se actualiza con la cuenta nueva; lo que no pueda seguir el origen (la cuenta del cliente o del proveedor) queda marcado como modificado a mano y se pierde si se regenera." : ""));
        if (motivo is null) return;
        var bien = true;
        foreach (var (ej, lista) in porEjercicio)
        {
            var contexto = new ProConta.Nucleo.Contexto.ContextoSociedadEjercicio(_ctx.IdSociedad, ej.IdSociedadEjercicio, ej.Ejercicio);
            bien &= await Escribir($"No he podido cambiar {que}", () => _ctx.Motor!.CambiarCuentaApuntesAsync(contexto, lista, codigo, _ctx.Actor!, motivo), catalogo: true);
            if (!bien) break;
        }
        if (bien) _avisar($"{Formatos.Plural(n, "apunte pasado", "apuntes pasados")} a la cuenta {codigo}.");
    }

    // ---------- cuadre (pie de la pantalla, solo el ejercicio de trabajo) ----------

    private EstadoCuadre EstadoCuadreActual => _sesion.Cuentas.Count == 0 ? EstadoCuadre.SinMovimientos : _sesion.CuadreDeLaVista().Estado;

    /// <summary>Estado para el color del pie: «verde», «ambar», «rojo» o vacío.</summary>
    public string ColorCuadre => EstadoCuadreActual switch { EstadoCuadre.Cuadrada => "verde", EstadoCuadre.EnCurso => "ambar", EstadoCuadre.SinCuadrar => "rojo", _ => "" };

    /// <summary>Texto del pie: la primera línea de las notas del cuadre, «Sin cuadrar», o el resumen de un mayor combinado.</summary>
    public string TextoCuadre
    {
        get
        {
            if (_sesion.Cuentas.Count == 0 || _sesion.Trabajo is null) return "";
            var (cuenta, estado, resumen) = _sesion.CuadreDeLaVista();
            if (cuenta is null) return estado == EstadoCuadre.SinMovimientos ? "" : $"Cuadre {_sesion.Trabajo.Ejercicio}: {resumen}";
            var primera = cuenta.Notas?.Split('\n').Select(x => x.Trim()).FirstOrDefault(x => x.Length > 0);
            var prefijo = $"Cuadre {_sesion.Trabajo.Ejercicio} · {CuadresMayor.Texto(estado == EstadoCuadre.SinMovimientos ? EstadoCuadre.SinCuadrar : estado).ToLowerInvariant()}";
            return primera is null ? prefijo : $"{prefijo}: {primera}" + (cuenta.Aviso is null ? "" : " · el saldo ha cambiado");
        }
    }

    public string? AyudaCuadre
    {
        get
        {
            if (_sesion.Cuentas.Count == 0) return null;
            var (cuenta, _, resumen) = _sesion.CuadreDeLaVista();
            var accion = PuedeEditarCuadre ? "Clic: ver o cambiar el cuadre de la cuenta" : "Para cambiar el cuadre, abre una sola subcuenta";
            return (resumen ?? (cuenta is null ? "" : $"Sin cuadrar en {_sesion.Trabajo?.Ejercicio}")) + Environment.NewLine + accion;
        }
    }

    /// <summary>El cuadre se edita con una sola subcuenta en la vista.</summary>
    public bool PuedeEditarCuadre => PuedeEscribir && _sesion.Trabajo is not null && _sesion.CuadreDeLaVista().Cuenta is not null;

    /// <summary>Abre el diálogo de cuadre de la cuenta de la vista (casilla «Cuenta cuadrada» y notas) y lo guarda.</summary>
    public async Task EditarCuadreAsync()
    {
        if (!PuedeEditarCuadre || _sesion.CuadreDeLaVista().Cuenta is not { } v) return;
        var cuenta = v.Cuenta;
        var info = new List<string> { $"Saldo en {_sesion.Trabajo!.Ejercicio}: {Formatos.Importe(v.Saldo)}" };
        if (v.Aviso is not null) info.Add(v.Aviso);
        if (v.Registro is { } r) info.Add($"Última modificación: {r.FechaHora:dd/MM/yyyy HH:mm} por {r.Operador}");
        if (v.Heredadas) info.Add("Las notas vienen del ejercicio anterior: se guardan en este al aceptar.");
        var resultado = _dialogos.EditarCuadre($"{cuenta} {_sesion.Nombre(cuenta)}", v.Registro?.Cuadrada == true && v.Aviso is null, v.Notas, string.Join(Environment.NewLine, info));
        if (resultado is null) return;
        try
        {
            await _sesion.GuardarCuadreAsync(cuenta, resultado.Value.Cuadrada, resultado.Value.Notas, _ctx.Actor!.Nombre, DateTime.Now);
            _avisar(resultado.Value.Cuadrada ? $"{cuenta} cuadrada en {_sesion.Trabajo.Ejercicio}." : $"Cuadre de {cuenta} guardado.");
            AvisarCuadre();
        }
        catch (Exception ex) { _dialogos.MostrarErrores("No he podido guardar el cuadre", [FallosLectura.Grabar(ex, "Mayor.Cuadre", "No he podido guardar el cuadre de la cuenta.", "Vuelve a guardarlo en un momento. Si se repite, pulsa «Copiar» en este aviso y pásaselo a quien te da soporte.")]); }
    }

    private void AvisarCuadre() => Avisar(nameof(TextoCuadre), nameof(AyudaCuadre), nameof(ColorCuadre), nameof(PuedeEditarCuadre));

    /// <summary>Hace un cambio por el motor y, si sale bien, vuelve a leer la vista (y el selector si cambian saldos); si no, explica por qué.</summary>
    private async Task<bool> Escribir(string titulo, Func<Task<ProConta.Nucleo.Resultados.Resultado<Guid>>> cambio, bool catalogo, bool recargar = true)
    {
        try
        {
            var r = await cambio();
            if (!r.EsCorrecto)
            {
                _dialogos.MostrarErrores(titulo, r.Errores);
                return false;
            }
        }
        catch (Exception ex)
        {
            _dialogos.MostrarErrores(titulo, [FallosLectura.Grabar(ex, "Mayor.Cambio", "No he podido guardar el cambio en la base de datos: no se ha guardado nada.", "Vuelve a cargar la vista (F5) y repite el cambio. Si se repite, pulsa «Copiar» en este aviso y pásaselo a quien te da soporte.")]);
            return false;
        }
        if (!recargar) return true;
        _releerOrigenes = true;
        await Ejecutar(async () =>
        {
            if (catalogo) await _sesion.RefrescarCatalogoAsync();
            await _sesion.CargarAsync();
        });
        return true;
    }

    /// <summary>Texto que describe la vista para imprimir o exportar: cuentas, ejercicios, vista y filtros.</summary>
    public string DescripcionVista()
    {
        var vista = Vista switch { VistaMayor.Compacto => "Compacto", VistaMayor.SoloPendientes => "Solo pendientes", VistaMayor.Agrupar700 => "Agrupar 700", VistaMayor.Mensual => "Mensual", _ => "Normal" };
        var partes = new List<string> { TextoCuenta.Replace("  ", " "), TextoEjercicios, "vista " + vista };
        partes.AddRange(_sesion.Etiquetas.Select(e => e.Texto));
        if (!string.IsNullOrWhiteSpace(_texto)) partes.Add($"texto «{_texto}»");
        return string.Join(" · ", partes);
    }
}
/// <summary>
/// Botón propio de la ventana del asiento (contabilidad/asientos 2026-11-30): cierra la ventana y hace su acción; sin poder hacerla,
/// sale desactivado y su ayuda dice por qué.
/// </summary>
public sealed record BotonVisorAsiento(string Texto, string Ayuda, string? PorQueNo, Action Hacer);
