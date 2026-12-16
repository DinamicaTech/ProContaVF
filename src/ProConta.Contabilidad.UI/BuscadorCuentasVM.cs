using ProConta.Contabilidad.CentrosCoste;
using ProConta.Contabilidad.Cuentas;
using ProConta.Nucleo.Contexto;
using ProConta.Nucleo.Resultados;
using ProConta.UI.Base.Modelos;

namespace ProConta.Contabilidad.UI;

/// <summary>
/// Buscador de cuentas del ejercicio de trabajo (contabilidad/cuenta-contable 2026-11-06), común a todas las pantallas.
/// Cada pantalla lo limita a sus grupos (la cuenta de gasto, al 6) y el operador puede quitar el filtro con una casilla.
/// «Crear subcuenta» elige la cuenta de tres cifras en un desplegable (código, nombre y descripción; por defecto, la de
/// la seleccionada) y después pide el código, que propone el siguiente libre, el nombre, la descripción y el centro de
/// coste por defecto.
/// </summary>
public sealed class BuscadorCuentasVM : ModeloVista
{
    private readonly ICatalogoCuentas _cuentas;
    private readonly ICatalogoCentrosCoste? _centrosCoste;
    private readonly ContextoSociedadEjercicio _trabajo;
    private List<CuentaContable> _todas = [];
    private string _texto;
    private bool _soloGrupos;
    private bool _soloConSaldo;
    private IReadOnlyList<CuentaContable> _resultados = [];
    private CuentaContable? _seleccionada;
    private string _estado = "Leyendo el plan de cuentas…";

    public BuscadorCuentasVM(ICatalogoCuentas cuentas, ContextoSociedadEjercicio trabajo, IReadOnlyList<string> grupos, string? texto = null,
        ICatalogoCentrosCoste? centrosCoste = null, bool soloSubcuentas = true, IReadOnlyList<string>? ampliados = null)
    {
        Ampliados = ampliados ?? [];
        SoloSubcuentas = soloSubcuentas;
        _cuentas = cuentas;
        _centrosCoste = centrosCoste;
        _trabajo = trabajo;
        Grupos = grupos;
        _soloGrupos = grupos.Count > 0;
        _texto = (texto ?? "").Trim();
    }

    public IReadOnlyList<string> Grupos { get; }

    /// <summary>
    /// Cuentas que se pueden elegir además al quitar el filtro (la cuenta de gasto: grupo 2, 406, 407 y 480; compras
    /// 2026-11-07 19:55). Vacía, sin el filtro vale cualquier cuenta.
    /// </summary>
    public IReadOnlyList<string> Ampliados { get; }

    /// <summary>Prefijos que limitan la lista ahora: los grupos con el filtro; sin él, los grupos y los ampliados (o ninguno).</summary>
    private IReadOnlyList<string>? Limite => _soloGrupos ? (HayGrupos ? Grupos : null) : Ampliados.Count > 0 ? [.. Grupos, .. Ampliados] : null;

    /// <summary>Texto de la ayuda de la casilla: qué más se puede elegir al quitarla.</summary>
    public string AyudaGrupos => Ampliados.Count == 0 ? "Quítala para ver todas las cuentas." : $"Quita la marca para elegir también cuentas que empiecen por {string.Join(", ", Ampliados)}";

    /// <summary>
    /// La lista solo enseña subcuentas (7 cifras o más), que son las que admiten apuntes; una pantalla que elige una
    /// cuenta (XXX, XXXX…) lo crea con false (contabilidad/cuenta-contable 2026-11-06 19:05).
    /// </summary>
    public bool SoloSubcuentas { get; }
    public bool HayGrupos => Grupos.Count > 0;
    public string TextoGrupos => Grupos.Count == 1 ? $"Solo el grupo {Grupos[0]}" : $"Solo los grupos {string.Join(", ", Grupos)}";
    public int Ejercicio => _trabajo.Ejercicio;

    public string Texto { get => _texto; set { if (Fijar(ref _texto, value ?? "")) Filtrar(); } }
    public bool SoloGrupos { get => _soloGrupos; set { if (Fijar(ref _soloGrupos, value)) Filtrar(); } }

    /// <summary>
    /// Solo las cuentas con saldo actual distinto de cero en el ejercicio de trabajo (la caché de CuentasContables que
    /// mantiene el motor de asientos); desmarcada al abrir (contabilidad/cuenta-contable 2026-11-25).
    /// </summary>
    public bool SoloConSaldo { get => _soloConSaldo; set { if (Fijar(ref _soloConSaldo, value)) Filtrar(); } }
    public IReadOnlyList<CuentaContable> Resultados { get => _resultados; private set => Fijar(ref _resultados, value); }
    public CuentaContable? Seleccionada { get => _seleccionada; set { if (Fijar(ref _seleccionada, value)) Avisar(nameof(CuentaPropuesta), nameof(FilaSeleccionada)); } }

    /// <summary>Las filas de la tabla de la ventana de cuentas (<see cref="Resultados"/> con el texto de su centro de coste).</summary>
    public IReadOnlyList<FilaBuscadorCuenta> Filas { get; private set; } = [];

    /// <summary>La fila de <see cref="Seleccionada"/>, para la selección de la tabla en los dos sentidos.</summary>
    public FilaBuscadorCuenta? FilaSeleccionada
    {
        get => _seleccionada is { } s ? Filas.FirstOrDefault(f => ReferenceEquals(f.Cuenta, s)) : null;
        set { if (value is not null) Seleccionada = value.Cuenta; }
    }
    public string Estado { get => _estado; private set => Fijar(ref _estado, value); }

    /// <summary>Centros de coste imputables de la sociedad, para el centro de coste por defecto de la subcuenta.</summary>
    public IReadOnlyList<CentroCoste> CentrosCoste { get; private set; } = [];

    /// <summary>Texto («código · nombre») de todos los centros de la sociedad, también los inactivos, para la columna de la lista.</summary>
    private Dictionary<int, string> _textosCentro = [];

    /// <summary>Lee las cuentas del ejercicio (y los centros de coste) y aplica el texto inicial.</summary>
    public async Task CargarAsync()
    {
        _todas = (await _cuentas.ListarAsync(_trabajo)).ToList();
        if (_centrosCoste is not null)
        {
            var centros = await _centrosCoste.ListarAsync(_trabajo.IdSociedad);
            _textosCentro = centros.GroupBy(c => c.IdCentroCoste).ToDictionary(g => g.Key, g => TextoCentro(g.First()));
            CentrosCoste = centros.Where(c => c.EstaActivo && c.EsImputable).OrderBy(c => c.RutaJerarquica, StringComparer.Ordinal).ToList();
        }
        Filtrar();
    }

    /// <summary>«código · nombre» de un centro de coste, como en el Diario y el Mayor.</summary>
    public static string TextoCentro(CentroCoste c) => $"{c.Codigo.Trim()} · {c.Nombre.Trim()}";

    /// <summary>
    /// Centro de coste por defecto de la cuenta (CuentasContables.IdCentroCostePredeterminado) para la columna de la lista;
    /// vacío si no tiene (contabilidad/cuenta-contable 2026-11-28).
    /// </summary>
    public string CentroDe(CuentaContable c) =>
        c.IdCentroCostePredeterminado is int id ? _textosCentro.GetValueOrDefault(id, $"Centro {id}") : "";

    private void Filtrar()
    {
        var lista = BuscadorCuentas.Filtrar(_todas, _texto, Limite, SoloSubcuentas);
        Resultados = _soloConSaldo ? lista.Where(c => Math.Round(c.SaldoActual, 2) != 0).ToList() : lista;
        Filas = Resultados.Select(c => new FilaBuscadorCuenta(c, CentroDe(c))).ToList();
        Avisar(nameof(Filas));
        Seleccionada = Resultados.FirstOrDefault(c => c.Codigo == _texto.Trim()) ?? Resultados.FirstOrDefault();
        Estado = Resultados.Count == 0
            ? _soloConSaldo && lista.Count > 0 ? "Ninguna cuenta que coincide tiene saldo. Quita «Solo con saldo» para verlas."
            : _soloGrupos && HayGrupos ? $"Ninguna cuenta del {(Grupos.Count == 1 ? "grupo " + Grupos[0] : "filtro")} coincide. Quita «{TextoGrupos}» o crea la subcuenta." : "Ninguna cuenta coincide. Puedes crear la subcuenta."
            : Resultados.Count == 1 ? "1 cuenta" : $"{Resultados.Count} cuentas";
        Avisar(nameof(FilaSeleccionada));
    }

    /// <summary>
    /// Cuentas del ejercicio en las que se puede crear una subcuenta: las de 3 a 6 cifras (XXX, XXXX…), activas y, con el
    /// filtro puesto, de los grupos de la pantalla.
    /// </summary>
    public IReadOnlyList<CuentaContable> CuentasPadre =>
        _todas.Where(c => c.Codigo.Length >= 3 && !BuscadorCuentas.EsSubcuenta(c.Codigo) && c.Codigo.All(char.IsAsciiDigit) && c.EstaActiva
                && (Limite is not { } limite || limite.Any(g => c.Codigo.StartsWith(g, StringComparison.Ordinal) || g.StartsWith(c.Codigo, StringComparison.Ordinal))))
            .OrderBy(c => c.Codigo, StringComparer.Ordinal).ToList();

    /// <summary>
    /// Cuenta que se propone para crear una subcuenta: la cuenta más larga de la que cuelga la seleccionada (6299 antes
    /// que 629) si es de los grupos de la pantalla (con el filtro quitado, una 572 no se propone para una cuenta de gasto);
    /// si no, la más larga que empieza el texto escrito; si no, el grupo de tres cifras o vacía.
    /// </summary>
    public string CuentaPropuesta
    {
        get
        {
            var padres = _todas.Where(c => c.Codigo.Length >= 3 && !BuscadorCuentas.EsSubcuenta(c.Codigo) && c.EstaActiva).Select(c => c.Codigo).ToList();
            string? Padre(string codigo) => padres.Where(p => codigo.Length > p.Length && codigo.StartsWith(p, StringComparison.Ordinal))
                .OrderByDescending(p => p.Length).FirstOrDefault();
            if (_seleccionada is { } s && EnGrupos(s.Codigo))
                return Padre(s.Codigo) ?? (s.Codigo.Length >= 3 ? s.Codigo[..3] : "");
            if (_texto.Length >= 3 && _texto.All(char.IsAsciiDigit))
                return padres.Where(p => _texto.StartsWith(p, StringComparison.Ordinal)).OrderByDescending(p => p.Length).FirstOrDefault() ?? _texto[..3];
            return Grupos.FirstOrDefault(g => g.Length == 3) ?? "";
        }
    }

    /// <summary>Sin grupos, cualquiera; con grupos, la que empieza por uno de ellos (aunque se haya quitado el filtro).</summary>
    private bool EnGrupos(string codigo) => !HayGrupos || Grupos.Concat(_soloGrupos ? [] : Ampliados).Any(g => codigo.StartsWith(g, StringComparison.Ordinal));

    /// <summary>Comprueba la cuenta (de 3 a 6 cifras) y devuelve el siguiente código libre de subcuenta, o el error.</summary>
    public async Task<Resultado<string>> SiguienteCodigoAsync(string cuenta)
    {
        var c = (cuenta ?? "").Trim();
        if (c.Length < 3 || BuscadorCuentas.EsSubcuenta(c) || !c.All(char.IsAsciiDigit))
            return Resultado<string>.Fallo(new Error("Cuentas.CuentaNoValida", "Elige la cuenta (de 3 a 6 cifras) en la que va la subcuenta.", null, null, "Por ejemplo, 629 o 6299. Si no está en la lista, escribe su código o pulsa «Nueva cuenta…»."));
        if (!_soloGrupos && Limite is { } ampliado && !ampliado.Any(g => c.StartsWith(g, StringComparison.Ordinal) || g.StartsWith(c, StringComparison.Ordinal)))
            return Resultado<string>.Fallo(new Error("Cuentas.FueraDeGrupo", $"La cuenta {c} no se puede usar aquí.", null, null,
                $"Elige una cuenta que empiece por {string.Join(", ", ampliado)}."));
        if (_soloGrupos && HayGrupos && !Grupos.Any(g => c.StartsWith(g, StringComparison.Ordinal) || g.StartsWith(c, StringComparison.Ordinal)))
            return Resultado<string>.Fallo(new Error("Cuentas.FueraDeGrupo", $"La cuenta {c} no es del {TextoGrupos.ToLowerInvariant().Replace("solo ", "")}.", null, null,
                $"Elige una cuenta del grupo o quita «{TextoGrupos}» en el buscador."));
        var siguiente = await _cuentas.SiguienteSubcuentaAsync(_trabajo, c);
        return siguiente is null
            ? Resultado<string>.Fallo(new Error("Cuentas.SinCodigos", $"No quedan códigos libres en la cuenta {c}.", null, null, "Escribe el código a mano o usa otra cuenta."))
            : Resultado<string>.Correcto(siguiente);
    }

    /// <summary>
    /// Código que se propone para una cuenta nueva (XXX, XXXX…): lo escrito en el buscador si tiene de 3 a 6 cifras y no
    /// existe en el ejercicio; si no, vacío (contabilidad/cuenta-contable 2026-11-30).
    /// </summary>
    public string CuentaNuevaPropuesta
    {
        get
        {
            var t = _texto.Trim();
            return t.Length >= 3 && !BuscadorCuentas.EsSubcuenta(t) && t.All(char.IsAsciiDigit) && !_todas.Any(c => c.Codigo.Trim() == t) ? t : "";
        }
    }

    /// <summary>
    /// Da de alta en el ejercicio de trabajo una cuenta de agrupación (de 3 a 6 cifras, no admite apuntes) que no existe en
    /// el plan, para crear después sus subcuentas: la 4759 para la 4759000 (contabilidad/cuenta-contable 2026-11-30).
    /// Cuelga de la cuenta del ejercicio cuyo código es el prefijo más largo del suyo, si la hay, y respeta el filtro de
    /// grupos como el paso 1 de «Crear subcuenta». Si el código se usó en otro ejercicio, trae esa misma cuenta.
    /// </summary>
    public async Task<Resultado<CuentaContable>> CrearCuentaAsync(string codigo, string nombre, string? descripcion = null)
    {
        var c = (codigo ?? "").Trim();
        var registro = $"Cuenta {c}";
        if (c.Length < 3 || BuscadorCuentas.EsSubcuenta(c) || !c.All(char.IsAsciiDigit))
            return Resultado<CuentaContable>.Fallo(new Error("Cuentas.CuentaNoValida", "El código de la cuenta tiene que tener de 3 a 6 cifras.", registro, null,
                "Por ejemplo, 4759. Las de 7 cifras o más son subcuentas: créalas en el paso siguiente."));
        if (!_soloGrupos && Limite is { } ampliado && !ampliado.Any(g => c.StartsWith(g, StringComparison.Ordinal) || g.StartsWith(c, StringComparison.Ordinal)))
            return Resultado<CuentaContable>.Fallo(new Error("Cuentas.FueraDeGrupo", $"La cuenta {c} no se puede usar aquí.", registro, null,
                $"Escribe una cuenta que empiece por {string.Join(", ", ampliado)}."));
        if (_soloGrupos && HayGrupos && !Grupos.Any(g => c.StartsWith(g, StringComparison.Ordinal) || g.StartsWith(c, StringComparison.Ordinal)))
            return Resultado<CuentaContable>.Fallo(new Error("Cuentas.FueraDeGrupo", $"La cuenta {c} no es del {TextoGrupos.ToLowerInvariant().Replace("solo ", "")}.", registro, null,
                $"Escribe una cuenta del grupo o quita «{TextoGrupos}» en el buscador."));
        if (_todas.Any(x => x.Codigo.Trim() == c))
            return Resultado<CuentaContable>.Fallo(new Error("Cuentas.Repetida", $"La cuenta {c} ya existe en el ejercicio {Ejercicio}.", registro, null,
                "Elígela en la lista de cuentas."));
        var padre = _todas.Where(x => x.Codigo.Trim().Length < c.Length && c.StartsWith(x.Codigo.Trim(), StringComparison.Ordinal))
            .OrderByDescending(x => x.Codigo.Trim().Length).FirstOrDefault();
        var alta = await _cuentas.AltaAsync(_trabajo, new AltaCuenta(c, nombre, padre?.IdCuentaContable, EsImputable: false, Descripcion: descripcion));
        if (!alta.EsCorrecto && alta.Errores.Count > 0 && alta.Errores[0].Codigo == "Cuentas.CodigoReservado")
            alta = await _cuentas.AltaOTraerSubcuentaAsync(_trabajo, c, nombre);
        if (!alta.EsCorrecto) return alta;
        _todas.Add(alta.Valor);
        Avisar(nameof(CuentasPadre));
        return alta;
    }

    /// <summary>
    /// Da de alta la subcuenta en el ejercicio de trabajo (bajo la cuenta de tres cifras si existe), con su descripción
    /// y su centro de coste por defecto, y la elige.
    /// </summary>
    public async Task<Resultado<CuentaContable>> CrearAsync(string cuenta, string codigo, string nombre, string? descripcion = null, int? idCentroCoste = null)
    {
        var c = (cuenta ?? "").Trim();
        var cod = (codigo ?? "").Trim();
        if (!cod.StartsWith(c, StringComparison.Ordinal) || cod.Length <= c.Length || !BuscadorCuentas.EsSubcuenta(cod))
            return Resultado<CuentaContable>.Fallo(new Error("Cuentas.CodigoFueraDeCuenta", $"El código de la subcuenta tiene que empezar por {c} y tener {BuscadorCuentas.LongitudSubcuenta} cifras o más.", null, null,
                "Corrige el código o vuelve al paso anterior para elegir otra cuenta."));
        var padre = await _cuentas.ResolverAsync(_trabajo, c);
        var alta = await _cuentas.AltaAsync(_trabajo, new AltaCuenta(cod, nombre, padre.EsCorrecto ? padre.Valor.IdCuentaContable : null,
            IdCentroCostePredeterminado: idCentroCoste, Descripcion: descripcion));
        if (!alta.EsCorrecto) return alta;
        _todas.Add(alta.Valor);
        _texto = cod;
        Avisar(nameof(Texto));
        Filtrar();
        Seleccionada = alta.Valor;
        return alta;
    }
}

/// <summary>Una fila del modo «apunte» de la ventana de cuentas: la subcuenta del ejercicio de trabajo y sus saldos guardados.</summary>
public sealed class FilaBuscadorCuenta(CuentaContable cuenta, string centroCoste)
{
    public CuentaContable Cuenta { get; } = cuenta;
    public string Codigo => Cuenta.Codigo;
    public string Nombre => Cuenta.Nombre;
    public string Descripcion => Cuenta.Descripcion ?? "";
    public string CentroCoste { get; } = centroCoste;
    public decimal SaldoInicial => Cuenta.SaldoInicial;
    public decimal SaldoActual => Cuenta.SaldoActual;
}
