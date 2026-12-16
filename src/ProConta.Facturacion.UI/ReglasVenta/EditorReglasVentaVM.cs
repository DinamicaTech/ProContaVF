using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Windows.Data;
using System.Windows.Input;
using ProConta.Facturacion.Ventas;
using ProConta.Mantenimiento;
using ProConta.Mantenimiento.UI;
using ProConta.Terceros.Busqueda;
using ProConta.UI.Base.Comandos;
using ProConta.UI.Base.Controles;
using ProConta.UI.Base.Formato;
using ProConta.UI.Base.Modelos;

namespace ProConta.Facturacion.UI.ReglasVenta;

/// <summary>Un trozo de la frase que resume la regla; los importantes van en negrita.</summary>
public sealed record TrozoFrase(string Texto, bool Negrita = false);

/// <summary>
/// Una regla de venta en la lista y en la ficha (facturacion/reservas 2026-11-29 17:35, maqueta v2). Edita una copia del registro del
/// proveedor de la tabla con los mismos campos de siempre: el IVA y el destinatario se eligen cada uno en una sola elección y se traducen a
/// CausaExencion/TipoIva y a FacturaAlHuesped.
/// </summary>
public sealed class FilaReglaVM : ModeloVista
{
    public const string Exenta = "E";
    public const string Sujeta = "S";
    public const string DelConcepto = "C";

    private readonly EditorReglasVentaVM _editor;
    private string _causa;
    private string _porcentaje;
    private string? _error;

    internal FilaReglaVM(EditorReglasVentaVM editor, RegistroMantenimiento guardado, bool nueva)
    {
        _editor = editor;
        Guardado = guardado.Copia();
        Registro = guardado.Copia();
        EsNueva = nueva;
        _causa = Registro.Texto("CausaExencion") ?? "E1";
        _porcentaje = Formato(Registro.Decimal("TipoIva"));
        ElegirClienteCommand = new ComandoDelegado(() => Cliente = Elegir("Cliente de la regla", RolBusqueda.Cliente, ("cliente", "clientes")), () => _editor.PuedeEditar);
        QuitarClienteCommand = new ComandoDelegado(() => Poner("IdCliente", null), () => _editor.PuedeEditar);
        ElegirAcreedorCommand = new ComandoDelegado(() => Acreedor = Elegir("Acreedor de la comisión", RolBusqueda.Proveedor, ("proveedor", "proveedores")), () => _editor.PuedeEditar);
        QuitarAcreedorCommand = new ComandoDelegado(() => Poner("IdAcreedor", null), () => _editor.PuedeEditar);
    }

    /// <summary>Lo que se edita; se guarda tal cual con el proveedor de la tabla.</summary>
    public RegistroMantenimiento Registro { get; private set; }
    /// <summary>Lo último guardado (o lo que se creó, en una regla nueva), para saber si hay cambios y para descartar.</summary>
    public RegistroMantenimiento Guardado { get; private set; }
    public bool EsNueva { get; private set; }

    private static readonly string[] CamposComparados =
        ["IdOrigenVenta", "IdActivo", "IdConcepto", "CausaExencion", "TipoIva", "IdCliente", "FacturaAlHuesped", "IdAcreedor", "Agrupar", "SepararPorActivo", "AlFacturar", "Activa"];

    public bool TieneCambios => EsNueva || CamposComparados.Any(c => !Igual(Registro[c], Guardado[c]));

    // ---------- a qué se aplica ----------
    public OpcionCampo? Origen
    {
        get => Buscar(_editor.Origenes, Registro["IdOrigenVenta"]);
        set { if (value is not null) Poner("IdOrigenVenta", value.Valor); }
    }

    public OpcionCampo? Activo
    {
        get => Buscar(_editor.Activos, Registro["IdActivo"]);
        set { if (value is not null) Poner("IdActivo", value.Valor); }
    }

    public bool Activa
    {
        get => Registro.Logico("Activa");
        set => Poner("Activa", value);
    }

    // ---------- qué se factura ----------
    public OpcionCampo? Concepto
    {
        get => Buscar(_editor.Conceptos, Registro["IdConcepto"]);
        set { if (value is not null) Poner("IdConcepto", value.Valor); }
    }

    /// <summary>«E» exenta (con su causa), «S» sujeta (con su porcentaje) o «C» con el IVA del concepto.</summary>
    public string ModoIva => Registro.Texto("CausaExencion") is not null ? Exenta : Registro["TipoIva"] is not null || _modoSujetaSinPorcentaje ? Sujeta : DelConcepto;
    private bool _modoSujetaSinPorcentaje;

    public bool EsExenta { get => ModoIva == Exenta; set { if (value) ElegirIva(Exenta); } }
    public bool EsSujeta { get => ModoIva == Sujeta; set { if (value) ElegirIva(Sujeta); } }
    public bool EsDelConcepto { get => ModoIva == DelConcepto; set { if (value) ElegirIva(DelConcepto); } }

    /// <summary>Causa de exención elegida (se recuerda aunque se pase un momento a «Sujeta»); elegirla deja la regla exenta.</summary>
    public OpcionCampo? Causa
    {
        get => Buscar(EditorReglasVentaVM.Causas, _causa);
        set
        {
            if (value?.Valor is not string c || c == _causa) return;
            _causa = c;
            ElegirIva(Exenta);
        }
    }

    /// <summary>Porcentaje escrito; escribirlo deja la regla sujeta.</summary>
    public string Porcentaje
    {
        get => _porcentaje;
        set
        {
            if ((value ?? "") == _porcentaje) return;
            _porcentaje = value ?? "";
            ElegirIva(Sujeta);
        }
    }

    private void ElegirIva(string modo)
    {
        _modoSujetaSinPorcentaje = modo == Sujeta;
        Registro["CausaExencion"] = modo == Exenta ? _causa : null;
        Registro["TipoIva"] = modo == Sujeta ? Leer(_porcentaje) : null;
        Cambiado();
    }

    // ---------- a quién se factura ----------
    public bool AlHuesped
    {
        get => Registro.Logico("FacturaAlHuesped");
        set => Poner("FacturaAlHuesped", value);
    }

    // Las opciones de los RadioButton solo actúan al marcarse: al pasar de una regla a otra, WPF desmarca la opción del grupo antes de
    // cambiar el enlace de la otra, y ese «false» llegaba a la regla que se dejaba y le quitaba la elección (incidencia del 2026-11-30 17:21:
    // «A cada huésped» volvía a «A la plataforma»).
    public bool APlataforma
    {
        get => !AlHuesped;
        set { if (value) AlHuesped = false; }
    }

    /// <summary>Opción «A cada huésped, con su nombre»: solo actúa al marcarse.</summary>
    public bool ACadaHuesped
    {
        get => AlHuesped;
        set { if (value) AlHuesped = true; }
    }

    /// <summary>Cliente de la regla; se elige en la ventana común «Buscar tercero».</summary>
    public OpcionCampo? Cliente
    {
        get => Elegida(_editor.Clientes, "IdCliente", _clienteElegido);
        set { if (value is not null) { _clienteElegido = value; Poner("IdCliente", value.Valor); } }
    }

    /// <summary>Acreedor de la comisión; sin él, es el mismo tercero que el cliente.</summary>
    public OpcionCampo? Acreedor
    {
        get => Elegida(_editor.Acreedores, "IdAcreedor", _acreedorElegido);
        set { if (value is not null) { _acreedorElegido = value; Poner("IdAcreedor", value.Valor); } }
    }

    // Lo elegido puede ser un alta posterior a las opciones que leyó la pantalla al abrirse: se recuerda con su nombre.
    private OpcionCampo? _clienteElegido;
    private OpcionCampo? _acreedorElegido;

    private OpcionCampo? Elegida(IReadOnlyList<OpcionCampo> opciones, string campo, OpcionCampo? elegida) =>
        Buscar(opciones, Registro[campo]) ?? (elegida is not null && Igual(elegida.Valor, Registro[campo]) ? elegida : null);

    /// <summary>Texto de los campos con lupa; vacío enseña su marca («Sin cliente…», «El mismo tercero que el cliente»).</summary>
    public string TextoCliente => Registro["IdCliente"] is null ? "" : Cliente?.Texto ?? "";
    public string TextoAcreedor => Registro["IdAcreedor"] is null ? "" : Acreedor?.Texto ?? "";

    public ICommand ElegirClienteCommand { get; }
    public ICommand QuitarClienteCommand { get; }
    public ICommand ElegirAcreedorCommand { get; }
    public ICommand QuitarAcreedorCommand { get; }

    private OpcionCampo? Elegir(string titulo, RolBusqueda rol, (string, string) nombre)
    {
        var t = _editor.ElegirTercero?.Invoke(PeticionTercero.DeRol(titulo, rol) with { Nombre = nombre });
        return t?.IdDelRol(rol) is int id ? new OpcionCampo(id, $"{t.Nombre} ({id})") : null;
    }

    public string EtiquetaCliente => AlHuesped ? "Cliente que presta su cuenta 430" : "Cliente";

    public string NotaCliente => AlHuesped
        ? "Los huéspedes se dan de alta como clientes y comparten la cuenta 430 de este."
        : "Una venta puede llevar otro si el huésped pide la factura a su nombre.";

    // ---------- cómo se agrupan ----------
    /// <summary>Con factura a cada huésped siempre es una por reserva: la agrupación guardada no se aplica y se enseña «sin agrupar».</summary>
    public OpcionCampo? Agrupar
    {
        get => Buscar(EditorReglasVentaVM.Agrupaciones, AlHuesped ? AgrupacionVentas.No : AgrupacionVentas.Normalizar(Registro.Texto("Agrupar")));
        set { if (!AlHuesped && value?.Valor is string a) Poner("Agrupar", a); }
    }

    public bool PuedeAgrupar => _editor.PuedeEditar && !AlHuesped;

    public string NotaAgrupar => AlHuesped ? "Al facturar a cada huésped siempre es una factura por reserva." : "Según la fecha de entrada de cada venta.";

    public bool SepararPorActivo
    {
        get => Registro.Logico("SepararPorActivo");
        set => Poner("SepararPorActivo", value);
    }

    public bool PuedeSeparar => _editor.PuedeEditar && !AlHuesped && AgrupacionVentas.Normalizar(Registro.Texto("Agrupar")) != AgrupacionVentas.No;

    public bool Validar
    {
        get => Registro.Texto("AlFacturar") == ReglaVenta.Validar;
        set => Poner("AlFacturar", value ? ReglaVenta.Validar : ReglaVenta.Borrador);
    }

    public bool Borrador
    {
        get => !Validar;
        set { if (value) Validar = false; }
    }

    /// <summary>Opción «Numerarlas, validarlas y generar su asiento»: solo actúa al marcarse.</summary>
    public bool NumerarYValidar
    {
        get => Validar;
        set { if (value) Validar = true; }
    }

    // ---------- lista ----------
    public string NombreOrigen => Origen?.Texto ?? "Sin origen";
    public bool EsGeneral => Registro["IdActivo"] is null;
    public string NombreActivo => EsGeneral ? "Todos los activos" : Activo?.Texto ?? "Activo que ya no existe";
    /// <summary>Orden dentro del origen: la general primero y después los activos por nombre.</summary>
    public string Orden => (EsGeneral ? "0" : "1") + NombreActivo;
    public bool Inactiva => !Activa;

    public string TextoIva => ModoIva switch
    {
        Exenta => $"Exenta {_causa}",
        Sujeta => $"{(Registro.Decimal("TipoIva") is decimal t ? Formato(t) : "?")} %",
        _ => "Del concepto",
    };

    /// <summary>Color de la pastilla del IVA: «ok» exenta, «aviso» sujeta, «neutro» la del concepto.</summary>
    public string NivelIva => ModoIva switch { Exenta => "ok", Sujeta => "aviso", _ => "neutro" };

    public string TextoFacturaA => AlHuesped ? "Huésped" : "Plataforma";

    public string TextoAgrupa => AlHuesped ? "Por reserva" : AgrupacionVentas.Normalizar(Registro.Texto("Agrupar")) switch
    {
        AgrupacionVentas.No => "No agrupar",
        AgrupacionVentas.Semanal => "Semanal",
        AgrupacionVentas.Quincenal => "Quincenal",
        AgrupacionVentas.Trimestral => "Trimestral",
        AgrupacionVentas.Anual => "Anual",
        _ => "Mensual",
    };

    public string AyudaFila => string.Concat(Frase.Select(t => t.Texto));

    // ---------- ficha ----------
    public string TituloFicha => $"{NombreOrigen} · {NombreActivo}";

    public string SubtituloFicha => (EsNueva ? "Nueva, sin guardar. " : "") + (EsGeneral ? "Regla general del origen" : "Regla propia de este activo: manda sobre la general");

    /// <summary>La frase que resume la regla (maqueta v2): cambia mientras se edita, para comprobar que dice lo que se quiere antes de guardar.</summary>
    public IReadOnlyList<TrozoFrase> Frase
    {
        get
        {
            var f = new List<TrozoFrase>();
            if (!Activa) f.Add(new("Regla inactiva: no se aplica. ", true));
            f.Add(new("Las ventas de "));
            f.Add(new(NombreOrigen, true));
            f.Add(new(EsGeneral ? " de todos los activos sin regla propia se facturan " : $" de «{NombreActivo}» se facturan "));
            var cliente = Nombre(Cliente);
            f.Add(new(AlHuesped
                ? cliente is null ? "a nombre de cada huésped (falta el cliente que presta su cuenta 430)" : $"a nombre de cada huésped, con la cuenta 430 de {cliente}"
                : cliente is null ? "al cliente que lleve cada venta" : $"a {cliente}", true));
            f.Add(new(", " + ModoIva switch
            {
                Exenta => $"exentas de IVA ({_causa})",
                Sujeta => $"con IVA del {(Registro.Decimal("TipoIva") is decimal t ? Formato(t) : "?")} % incluido en el importe",
                _ => "con el IVA de su concepto",
            } + ": "));
            var agrupar = AgrupacionVentas.Normalizar(Registro.Texto("Agrupar"));
            f.Add(new(AlHuesped || agrupar == AgrupacionVentas.No ? "una factura por reserva" : "una factura " + agrupar switch
            {
                AgrupacionVentas.Semanal => "a la semana",
                AgrupacionVentas.Quincenal => "a la quincena",
                AgrupacionVentas.Trimestral => "al trimestre",
                AgrupacionVentas.Anual => "al año",
                _ => "al mes",
            } + (SepararPorActivo ? " por activo" : " para todos los activos")));
            f.Add(new(", y quedan "));
            f.Add(new(Validar ? "numeradas y contabilizadas" : "en borrador", true));
            f.Add(new("."));
            return f;
        }
    }

    /// <summary>Lo que impide guardarla (lo último que dijo «Guardar»), o null.</summary>
    public string? Error
    {
        get => _error;
        internal set { if (Fijar(ref _error, value)) Avisar(nameof(HayError)); }
    }

    public bool HayError => _error is not null;

    // ---------- interno ----------
    internal void Guardada(RegistroMantenimiento guardado)
    {
        Guardado = guardado.Copia();
        Registro = guardado.Copia();
        EsNueva = false;
        _causa = Registro.Texto("CausaExencion") ?? _causa;
        _porcentaje = Formato(Registro.Decimal("TipoIva"));
        _modoSujetaSinPorcentaje = false;
        Error = null;
        Refrescar();
    }

    internal void Descartar()
    {
        Registro = Guardado.Copia();
        _causa = Registro.Texto("CausaExencion") ?? "E1";
        _porcentaje = Formato(Registro.Decimal("TipoIva"));
        _modoSujetaSinPorcentaje = false;
        Error = null;
        Refrescar();
    }

    /// <summary>Errores propios de la ficha, además de los del proveedor: «Sujeta» sin porcentaje.</summary>
    internal IEnumerable<string> ErroresFicha()
    {
        if (ModoIva == Sujeta && Leer(_porcentaje) is null)
            yield return _porcentaje.Trim().Length == 0 ? "Escribe el porcentaje de IVA (por ejemplo 10) o elige «Exenta» o «Con el IVA del concepto»." : $"«{_porcentaje.Trim()}» no es un porcentaje: escribe un número, por ejemplo 10.";
    }

    private void Poner(string campo, object? valor)
    {
        if (Igual(Registro[campo], valor)) return;
        Registro[campo] = valor;
        Cambiado();
    }

    private void Cambiado()
    {
        Error = null;
        Refrescar();
        _editor.FilaCambiada(this);
    }

    internal void Refrescar() => Avisar(nameof(Origen), nameof(Activo), nameof(Activa), nameof(Inactiva), nameof(Concepto), nameof(ModoIva), nameof(EsExenta), nameof(EsSujeta),
        nameof(EsDelConcepto), nameof(Causa), nameof(Porcentaje), nameof(AlHuesped), nameof(APlataforma), nameof(ACadaHuesped), nameof(Cliente), nameof(Acreedor), nameof(TextoCliente), nameof(TextoAcreedor), nameof(EtiquetaCliente),
        nameof(NotaCliente), nameof(Agrupar), nameof(PuedeAgrupar), nameof(NotaAgrupar), nameof(SepararPorActivo), nameof(PuedeSeparar), nameof(Validar), nameof(Borrador), nameof(NumerarYValidar),
        nameof(NombreOrigen), nameof(EsGeneral), nameof(NombreActivo), nameof(Orden), nameof(TextoIva), nameof(NivelIva), nameof(TextoFacturaA), nameof(TextoAgrupa),
        nameof(AyudaFila), nameof(TituloFicha), nameof(SubtituloFicha), nameof(Frase), nameof(TieneCambios), nameof(EsNueva));

    private static string? Nombre(OpcionCampo? o) => o?.Valor is null ? null : System.Text.RegularExpressions.Regex.Replace(o.Texto, @" \([^)]*\)$", "");

    internal static OpcionCampo? Buscar(IReadOnlyList<OpcionCampo> opciones, object? valor) => opciones.FirstOrDefault(o => Igual(o.Valor, valor));

    internal static bool Igual(object? a, object? b)
    {
        if (a is null || (a is string sa && sa.Trim().Length == 0)) return b is null || (b is string sb0 && sb0.Trim().Length == 0);
        if (b is null || (b is string sb && sb.Trim().Length == 0)) return false;
        if (a is bool ba && b is bool bb) return ba == bb;
        if (a is IConvertible && b is IConvertible && a is not string && b is not string)
            try { return Convert.ToDecimal(a, CultureInfo.InvariantCulture) == Convert.ToDecimal(b, CultureInfo.InvariantCulture); } catch (FormatException) { } catch (InvalidCastException) { }
        return string.Equals(Convert.ToString(a, CultureInfo.InvariantCulture)?.Trim(), Convert.ToString(b, CultureInfo.InvariantCulture)?.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    private static decimal? Leer(string texto) =>
        decimal.TryParse(texto.Trim().TrimEnd('%').Trim(), NumberStyles.Number, CultureInfo.CurrentCulture, out var d) ? d : null;

    private static string Formato(decimal? d) => d is decimal x ? x.ToString("0.##", CultureInfo.CurrentCulture) : "";
}

/// <summary>
/// Ficha propia de «Reglas de venta» en Parámetros y tablas (facturacion/reservas 2026-11-29 17:35, maqueta v2 validada): lista agrupada por
/// origen con la regla general primero y las columnas IVA, Factura a y Agrupa; selección normal de Windows; ficha de una regla con la frase
/// que la resume y cuatro apartados; clic derecho con «Duplicar para otro activo» y «Borrar…»; «Nueva regla…» en la cabecera; Guardar y
/// Descartar al pie. Sin datos ni esquema nuevos: lee, valida, guarda y borra con el proveedor de la tabla.
/// </summary>
public sealed class EditorReglasVentaVM : ModeloVista, IEditorMantenimiento
{
    private readonly IProveedorMantenimiento _reglas;
    private readonly ContextoMantenimiento _contexto;
    private readonly Action<string> _avisar;
    private readonly Func<string, string, IReadOnlyList<string>?, OpcionMensaje[], int> _preguntar;
    private readonly Func<EditorReglasVentaVM, object> _crearVista;
    private readonly ObservableCollection<FilaReglaVM> _filas = [];
    private object? _vista;
    private IReadOnlyList<FilaReglaVM> _seleccion = [];

    public EditorReglasVentaVM(IProveedorMantenimiento reglas, ContextoMantenimiento contexto, Action<string> avisar,
        Func<string, string, IReadOnlyList<string>?, OpcionMensaje[], int> preguntar, Func<EditorReglasVentaVM, object>? crearVista = null)
    {
        _reglas = reglas;
        _contexto = contexto;
        _avisar = avisar;
        _preguntar = preguntar;
        _crearVista = crearVista ?? (vm => new VistaReglasVenta(vm));
        Filas = new ListCollectionView(_filas);
        Filas.GroupDescriptions.Add(new PropertyGroupDescription(nameof(FilaReglaVM.NombreOrigen)));
        Filas.SortDescriptions.Add(new SortDescription(nameof(FilaReglaVM.NombreOrigen), ListSortDirection.Ascending));
        Filas.SortDescriptions.Add(new SortDescription(nameof(FilaReglaVM.Orden), ListSortDirection.Ascending));
        if (Filas is ICollectionViewLiveShaping vivo && vivo.CanChangeLiveGrouping)
        {
            vivo.LiveGroupingProperties.Add(nameof(FilaReglaVM.NombreOrigen));
            vivo.LiveSortingProperties.Add(nameof(FilaReglaVM.NombreOrigen));
            vivo.LiveSortingProperties.Add(nameof(FilaReglaVM.Orden));
            vivo.IsLiveGrouping = true;
            vivo.IsLiveSorting = true;
        }

        NuevaCommand = new ComandoDelegado(() => _ = NuevaAsync(), () => PuedeCrear);
        BorrarCommand = new ComandoDelegado(() => _ = BorrarAsync(), () => PuedeEditar && _seleccion.Count > 0);
        DuplicarCommand = new ComandoDelegado(p => { if (p is OpcionCampo a) Duplicar(a); }, p => PuedeCrear && Actual is not null && p is OpcionCampo);
        GuardarCommand = new ComandoDelegado(() => _ = GuardarAsync(), () => PuedeEditar && TieneCambios);
        DescartarCommand = new ComandoDelegado(Descartar, () => TieneCambios);
    }

    /// <summary>Ventana común «Buscar tercero»; null si no está disponible.</summary>
    public Func<PeticionTercero, TerceroEncontrado?>? ElegirTercero { get; init; }

    // ---------- opciones (las del proveedor de la tabla, que las prepara al listar) ----------
    public IReadOnlyList<OpcionCampo> Origenes { get; private set; } = [];
    public IReadOnlyList<OpcionCampo> Activos { get; private set; } = [];
    public IReadOnlyList<OpcionCampo> Conceptos { get; private set; } = [];
    public IReadOnlyList<OpcionCampo> Clientes { get; private set; } = [];
    public IReadOnlyList<OpcionCampo> Acreedores { get; private set; } = [];

    /// <summary>Causas de exención (artículos 20 a 25 de la Ley del IVA y otras).</summary>
    public static IReadOnlyList<OpcionCampo> Causas { get; } =
    [
        new("E1", "E1 · artículo 20 (alquiler sin servicios de hostelería)"), new("E2", "E2 · artículo 21"), new("E3", "E3 · artículo 22"),
        new("E4", "E4 · artículos 23 y 24"), new("E5", "E5 · artículo 25"), new("E6", "E6 · otros"),
    ];

    /// <summary>«Una factura …» de la ficha, con los mismos códigos que «Agrupar ventas».</summary>
    public static IReadOnlyList<OpcionCampo> Agrupaciones { get; } =
    [
        new(AgrupacionVentas.No, "por cada venta, sin agrupar"), new(AgrupacionVentas.Semanal, "por semana, de lunes a domingo"), new(AgrupacionVentas.Quincenal, "por quincena (1–15 y 16–fin de mes)"),
        new(AgrupacionVentas.Mensual, "por mes"), new(AgrupacionVentas.Trimestral, "por trimestre"), new(AgrupacionVentas.Anual, "por año"),
    ];

    // ---------- lista y selección ----------
    public ListCollectionView Filas { get; }
    public IReadOnlyList<FilaReglaVM> Todas => _filas;

    /// <summary>La vista la fija al cambiar la selección de la tabla.</summary>
    public IReadOnlyList<FilaReglaVM> Seleccion
    {
        get => _seleccion;
        set
        {
            _seleccion = value ?? [];
            Avisar(nameof(Seleccion), nameof(Actual), nameof(HayUna), nameof(HayVarias), nameof(NadaElegido), nameof(TextoVarias), nameof(TextoBorrar), nameof(ActivosParaDuplicar),
                nameof(HayActivosParaDuplicar), nameof(AyudaDuplicar), nameof(Recuento));
            CommandManager.InvalidateRequerySuggested();
        }
    }

    /// <summary>La vista selecciona estas filas (al crear, duplicar o tras un error al guardar).</summary>
    public event EventHandler<IReadOnlyList<FilaReglaVM>>? SeleccionPedida;

    public FilaReglaVM? Actual => _seleccion.Count == 1 ? _seleccion[0] : null;
    public bool HayUna => Actual is not null;
    public bool HayVarias => _seleccion.Count > 1;
    public bool NadaElegido => _seleccion.Count == 0;
    public string TextoVarias => $"{_seleccion.Count} reglas seleccionadas";
    public string TextoBorrar => _seleccion.Count > 1 ? $"Borrar las {_seleccion.Count} reglas…" : "Borrar…";

    public string Recuento
    {
        get
        {
            var origenes = _filas.Select(f => f.NombreOrigen).Distinct().Count();
            var t = $"{Formatos.Plural(_filas.Count, "regla", "reglas")} en {Formatos.Plural(origenes, "origen", "orígenes")}";
            return _seleccion.Count > 1 ? $"{t} · {_seleccion.Count} seleccionadas" : t;
        }
    }

    /// <summary>Activos del mismo origen que aún no tienen regla propia: a los que se puede duplicar la regla elegida.</summary>
    public IReadOnlyList<OpcionCampo> ActivosParaDuplicar => Actual is not { } a ? [] :
        Activos.Where(x => x.Valor is not null && !_filas.Any(f => FilaReglaVM.Igual(f.Registro["IdOrigenVenta"], a.Registro["IdOrigenVenta"]) && FilaReglaVM.Igual(f.Registro["IdActivo"], x.Valor))).ToList();

    public bool HayActivosParaDuplicar => ActivosParaDuplicar.Count > 0;

    public string AyudaDuplicar => HayActivosParaDuplicar
        ? "Crea una regla igual para otro activo del mismo origen; se guarda con «Guardar»"
        : "Todos los activos de este origen ya tienen su regla: cambia la suya";

    // ---------- permisos ----------
    private bool _soloLectura;
    public bool SoloLectura { get => _soloLectura; private set { if (Fijar(ref _soloLectura, value)) Avisar(nameof(PuedeEditar), nameof(PuedeCrear)); } }
    public bool PuedeEditar => !SoloLectura;
    public bool PuedeCrear => PuedeEditar && _reglas.PermiteAlta;

    // ---------- comandos ----------
    public ICommand NuevaCommand { get; }
    public ICommand BorrarCommand { get; }
    public ICommand DuplicarCommand { get; }
    public ICommand GuardarCommand { get; }
    public ICommand DescartarCommand { get; }

    // ---------- IEditorMantenimiento ----------
    public object Vista => _vista ??= _crearVista(this);

    public bool TieneCambios => _filas.Any(f => f.TieneCambios);

    public int NumeroCambios => _filas.Count(f => f.TieneCambios);

    public string TextoCambios => NumeroCambios == 0 ? "Sin cambios" : Formatos.Plural(NumeroCambios, "regla con cambios sin guardar", "reglas con cambios sin guardar");

    /// <summary>Pie: los cambios sin guardar o, si «Guardar» se ha detenido, por qué.</summary>
    public string MensajePie => _filas.FirstOrDefault(f => f.HayError) is { } e ? $"No se ha guardado «{e.TituloFicha}»: {e.Error}" : TextoCambios;

    public bool HayErrorPie => _filas.Any(f => f.HayError);

    public IReadOnlyList<string> DescribirCambios() =>
        _filas.Where(f => f.TieneCambios).Select(f => f.EsNueva ? $"«{f.TituloFicha}»: regla nueva" : $"«{f.TituloFicha}»: cambiada").ToList();

    public async Task CargarAsync(bool soloLectura)
    {
        SoloLectura = soloLectura || _reglas.MotivoSoloConsulta is not null;
        var registros = await _reglas.ListarAsync(_contexto);
        var campos = _reglas.Campos;
        IReadOnlyList<OpcionCampo> De(string clave) => campos.FirstOrDefault(c => string.Equals(c.Clave, clave, StringComparison.OrdinalIgnoreCase))?.Opciones ?? [];
        Origenes = De("IdOrigenVenta");
        Activos = De("IdActivo");
        Conceptos = De("IdConcepto");
        Clientes = De("IdCliente");
        Acreedores = De("IdAcreedor");
        Avisar(nameof(Origenes), nameof(Activos), nameof(Conceptos), nameof(Clientes), nameof(Acreedores));
        var anterior = Actual?.Registro.Clave;
        _filas.Clear();
        foreach (var r in registros) _filas.Add(new FilaReglaVM(this, r, nueva: false));
        Refrescar();
        var elegida = _filas.FirstOrDefault(f => anterior is not null && FilaReglaVM.Igual(f.Registro.Clave, anterior)) ?? Primera();
        Pedir(elegida is null ? [] : [elegida]);
    }

    public async Task<bool> GuardarAsync()
    {
        if (SoloLectura) { _avisar("Tu perfil es de consulta: no puedes cambiar las reglas de venta."); return false; }
        var pendientes = _filas.Where(f => f.TieneCambios).ToList();
        if (pendientes.Count == 0) return true;
        foreach (var f in pendientes)
        {
            var errores = f.ErroresFicha().Concat(_reglas.Validar(f.Registro).Select(e => e.Mensaje)).ToList();
            if (errores.Count == 0) continue;
            return Detener(f, string.Join(" ", errores));
        }
        var guardadas = 0;
        foreach (var f in pendientes)
        {
            (RegistroMantenimiento? Registro, string? Error) r;
            try
            {
                var res = await _reglas.GuardarAsync(f.Registro, _contexto);
                r = res.EsCorrecto ? (res.Valor, null) : (null, res.Error?.TextoOperador() ?? "no se ha podido guardar.");
            }
            catch (Exception ex) when (ex is ProConta.Datos.Persistencia.ExcepcionDatos or InvalidOperationException)
            {
                r = (null, ex is ProConta.Datos.Persistencia.ExcepcionDatos d ? d.Error.TextoOperador()
                    : ProConta.Datos.Persistencia.ErrorDeExcepcion.Texto(ex, "no he podido guardarla.", "Ha fallado algo inesperado al grabarla.",
                        "Revisa sus datos y vuelve a pulsar «Guardar»; si se repite, avisa a quien te da soporte."));
            }
            if (r.Registro is null)
            {
                if (guardadas > 0) _avisar($"Guardadas {Formatos.Plural(guardadas, "regla", "reglas")}; falta «{f.TituloFicha}».");
                return Detener(f, r.Error!);
            }
            f.Guardada(r.Registro);
            guardadas++;
        }
        Refrescar();
        _avisar($"Guardado: {Formatos.Plural(guardadas, "regla de venta", "reglas de venta")}. Vale para todo lo que aún esté pendiente de facturar.");
        return true;
    }

    public void Descartar()
    {
        var nuevas = _filas.Where(f => f.EsNueva).ToList();
        foreach (var f in nuevas) _filas.Remove(f);
        foreach (var f in _filas) f.Descartar();
        Refrescar();
        if (_seleccion.Any(nuevas.Contains)) Pedir(Primera() is { } p ? [p] : []);
        _avisar("Cambios de las reglas de venta descartados.");
    }

    // ---------- acciones ----------
    private async Task NuevaAsync()
    {
        if (!PuedeCrear) return;
        var r = await _reglas.NuevoAsync(_contexto);
        // Del origen de la regla elegida (o el primero): lo normal es añadir la de un activo al origen que se está mirando.
        r["IdOrigenVenta"] ??= Actual?.Registro["IdOrigenVenta"] ?? Origenes.FirstOrDefault()?.Valor;
        Anadir(new FilaReglaVM(this, r, nueva: true));
    }

    private void Duplicar(OpcionCampo activo)
    {
        if (Actual is not { } origen || !PuedeCrear) return;
        var copia = origen.Registro.Copia();
        copia.Clave = null;
        copia.Bloqueos.Clear();
        copia["IdActivo"] = activo.Valor;
        Anadir(new FilaReglaVM(this, copia, nueva: true));
    }

    private void Anadir(FilaReglaVM fila)
    {
        _filas.Add(fila);
        Refrescar();
        Pedir([fila]);
    }

    private async Task BorrarAsync()
    {
        var elegidas = _seleccion.ToList();
        if (elegidas.Count == 0 || !PuedeEditar) return;
        var titulo = elegidas.Count == 1 ? "Borrar la regla de venta" : $"Borrar {elegidas.Count} reglas de venta";
        var mensaje = (elegidas.Count == 1 ? $"¿Borro la regla «{elegidas[0].TituloFicha}»?" : $"¿Borro estas {elegidas.Count} reglas?") +
            " Lo que ya está facturado no cambia. Las ventas pendientes de un activo sin regla propia pasan a usar la regla general de su origen; sin ella, se quedan sin facturar hasta que tengan una.";
        var opcion = _preguntar(titulo, mensaje, elegidas.Count > 1 ? elegidas.Select(f => f.TituloFicha).ToList() : null,
        [
            new OpcionMensaje(elegidas.Count == 1 ? "Borrar" : $"Borrar las {elegidas.Count}", "Borra las reglas elegidas", Principal: true, Peligro: true),
            new OpcionMensaje("Cancelar", "No borra nada", Cancelar: true),
        ]);
        if (opcion != 0) return;
        var fallos = new List<string>();
        foreach (var f in elegidas)
        {
            if (!f.EsNueva)
            {
                var r = await _reglas.EliminarAsync(f.Guardado, _contexto);
                if (!r.EsCorrecto) { fallos.Add($"«{f.TituloFicha}»: {r.Error?.TextoOperador()}"); continue; }
            }
            _filas.Remove(f);
        }
        Refrescar();
        Pedir(Primera() is { } p ? [p] : []);
        var borradas = elegidas.Count - fallos.Count;
        if (fallos.Count == 0) _avisar($"Borradas {Formatos.Plural(borradas, "regla de venta", "reglas de venta")}.");
        else _preguntar("Borrar reglas de venta", $"{(borradas > 0 ? $"He borrado {Formatos.Plural(borradas, "regla", "reglas")}, pero n" : "N")}o he podido borrar {Formatos.Plural(fallos.Count, "regla", "reglas")}. Vuelve a intentarlo; si sigue fallando, cierra y abre la pantalla.", fallos,
            [new OpcionMensaje("Entendido", "Cierra el aviso", Principal: true, Cancelar: true)]);
    }

    // ---------- interno ----------
    internal void FilaCambiada(FilaReglaVM? fila)
    {
        Avisar(nameof(TieneCambios), nameof(NumeroCambios), nameof(TextoCambios), nameof(MensajePie), nameof(HayErrorPie), nameof(Recuento), nameof(ActivosParaDuplicar),
            nameof(HayActivosParaDuplicar), nameof(AyudaDuplicar));
        CommandManager.InvalidateRequerySuggested();
    }

    private bool Detener(FilaReglaVM fila, string error)
    {
        fila.Error = error;
        FilaCambiada(fila);
        Pedir([fila]);
        _avisar($"No he guardado «{fila.TituloFicha}»: {error}");
        return false;
    }

    private FilaReglaVM? Primera() => Filas.Cast<FilaReglaVM>().FirstOrDefault();

    private void Pedir(IReadOnlyList<FilaReglaVM> filas)
    {
        Seleccion = filas;
        SeleccionPedida?.Invoke(this, filas);
    }

    private void Refrescar() => FilaCambiada(null);
}
