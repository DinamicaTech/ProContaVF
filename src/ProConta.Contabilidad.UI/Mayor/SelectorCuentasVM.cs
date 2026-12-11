using ProConta.Contabilidad.Mayor;
using ProConta.UI.Base.Formato;
using ProConta.UI.Base.Modelos;

namespace ProConta.Contabilidad.UI.Mayor;

/// <summary>Una cuenta en la lista del selector, con sus importes ya formateados para la rejilla.</summary>
public sealed class CuentaSelectorVM(CuentaMayor c)
{
    public CuentaMayor Cuenta { get; } = c;
    public string Codigo => Cuenta.Codigo;
    public string Nombre => Cuenta.Nombre;
    public string Descripcion => Cuenta.Descripcion ?? "";
    /// <summary>Centro de coste por defecto de la subcuenta («código · nombre»); vacío en las de grupo y en las que no tienen.</summary>
    public string CentroCoste => Cuenta.CentroCoste ?? "";
    public decimal SaldoSinApertura => Cuenta.SaldoSinApertura;
    public decimal Saldo => Cuenta.Saldo;
    public int Apuntes => Cuenta.Apuntes;
    public string Tipo => Cuenta.EsSubcuenta ? "" : "Grupo";
    /// <summary>Cuadre del ejercicio de trabajo: «Cuadrada», «En curso», «Sin cuadrar» o vacío si no tiene movimientos; la ayuda dice de cada ejercicio cuándo y quién la marcó.</summary>
    public string Cuadre => CuadresMayor.Texto(Cuenta.Cuadre);
    public string? AyudaCuadre => Cuenta.AyudaCuadre;
}

/// <summary>
/// Selector de cuentas del Mayor: búsqueda por código o nombre y los filtros del antiguo (solo subcuentas, con movimientos,
/// con saldo, con saldo sin la apertura), calculados sobre los ejercicios elegidos. Un código corto se puede elegir tal cual
/// para ver todas sus subcuentas juntas.
/// </summary>
public sealed class SelectorCuentasVM : ModeloVista
{
    private readonly IReadOnlyList<CuentaMayor> _catalogo;
    private string _texto = "";
    private bool _soloSubcuentas, _conMovimientos, _conSaldo, _conSaldoSinApertura, _noCuadradas;
    private IReadOnlyList<CuentaSelectorVM> _resultados = [];

    public SelectorCuentasVM(IReadOnlyList<CuentaMayor> catalogo, FiltroCuentasMayor filtro, string ejercicios)
    {
        _catalogo = catalogo;
        _soloSubcuentas = filtro.SoloSubcuentas;
        _conMovimientos = filtro.ConMovimientos;
        _conSaldo = filtro.ConSaldo;
        _conSaldoSinApertura = filtro.ConSaldoSinApertura;
        _noCuadradas = filtro.NoCuadradas;
        Ejercicios = ejercicios;
        Filtrar();
    }

    /// <summary>Ejercicios sobre los que se calculan saldos y apuntes («Ejercicios 2025, 2026»).</summary>
    public string Ejercicios { get; }

    public string Texto { get => _texto; set { if (Fijar(ref _texto, value ?? "")) Filtrar(); } }
    public bool SoloSubcuentas { get => _soloSubcuentas; set { if (Fijar(ref _soloSubcuentas, value)) Filtrar(); } }
    public bool ConMovimientos { get => _conMovimientos; set { if (Fijar(ref _conMovimientos, value)) Filtrar(); } }
    public bool ConSaldo { get => _conSaldo; set { if (Fijar(ref _conSaldo, value)) Filtrar(); } }
    public bool ConSaldoSinApertura { get => _conSaldoSinApertura; set { if (Fijar(ref _conSaldoSinApertura, value)) Filtrar(); } }
    public bool NoCuadradas { get => _noCuadradas; set { if (Fijar(ref _noCuadradas, value)) Filtrar(); } }

    public FiltroCuentasMayor Filtro => new(_soloSubcuentas, _conMovimientos, _conSaldo, _conSaldoSinApertura, NoCuadradas: _noCuadradas);

    public IReadOnlyList<CuentaSelectorVM> Resultados { get => _resultados; private set => Fijar(ref _resultados, value); }

    public string Estado => Formatos.Plural(Resultados.Count, "cuenta", "cuentas") + " · saldos y apuntes de " + Ejercicios.ToLowerInvariant() +
                            (Resultados.Count == 0 && _catalogo.Count > 0 ? ". Ninguna cumple los filtros: quita alguno o cambia el texto." : "");

    /// <summary>El texto es un código corto (solo cifras) que no es una subcuenta: se puede ver todo lo que empieza por él.</summary>
    public string? CodigoCorto
    {
        get
        {
            var t = _texto.Trim();
            if (t.Length == 0 || !t.All(char.IsDigit) || SelectorCuentasMayor.EsExacta(t, _catalogo)) return null;
            return _catalogo.Any(c => c.EsSubcuenta && c.Codigo.StartsWith(t, StringComparison.Ordinal)) ? t : null;
        }
    }

    public string TextoCodigoCorto => CodigoCorto is { } c
        ? $"Ver todas las que empiezan por {c} ({_catalogo.Count(x => x.EsSubcuenta && x.Codigo.StartsWith(c, StringComparison.Ordinal))})"
        : "";

    /// <summary>Tope de «Rellenar con…» de las recientes (contabilidad/mayor 2026-12-11): como mucho estas subcuentas.</summary>
    public const int MaximoRelleno = 500;

    /// <summary>
    /// Subcuentas con que «Rellenar con…» llena las recientes: las de la lista filtrada que admiten apuntes (las cuentas de grupo no entran),
    /// por código y hasta <see cref="MaximoRelleno"/>.
    /// </summary>
    public IReadOnlyList<string> SubcuentasRelleno =>
        Resultados.Where(r => r.Cuenta.EsSubcuenta).Select(r => r.Codigo).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).Take(MaximoRelleno).ToList();

    /// <summary>Subcuentas de la lista filtrada, sin el tope.</summary>
    public int TotalSubcuentasRelleno => Resultados.Where(r => r.Cuenta.EsSubcuenta).Select(r => r.Codigo).Distinct(StringComparer.Ordinal).Count();

    public bool PuedeRellenar => TotalSubcuentasRelleno > 0;

    /// <summary>Texto del botón de «Rellenar con…»: cuántas subcuentas entran en la lista.</summary>
    public string TextoRellenar => TotalSubcuentasRelleno switch
    {
        0 => "Rellenar la lista",
        > MaximoRelleno => $"Rellenar con las {MaximoRelleno} primeras (de {TotalSubcuentasRelleno})",
        1 => "Rellenar la lista con 1 subcuenta",
        var n => $"Rellenar la lista con {n} subcuentas",
    };

    public string AyudaRellenar => PuedeRellenar
        ? "Pone en las recientes las subcuentas de esta lista (sin las cuentas de grupo), ordenadas por código, para revisarlas una a una" +
          (TotalSubcuentasRelleno > MaximoRelleno ? $". Solo caben {MaximoRelleno}: afina los filtros para que entren todas." : "")
        : "Ninguna subcuenta cumple los filtros: quita alguno o cambia el texto";

    private void Filtrar()
    {
        Resultados = SelectorCuentasMayor.Filtrar(_catalogo, Filtro with { Texto = _texto }).Select(c => new CuentaSelectorVM(c)).ToList();
        Avisar(nameof(Estado), nameof(CodigoCorto), nameof(TextoCodigoCorto), nameof(SubcuentasRelleno), nameof(TotalSubcuentasRelleno),
            nameof(PuedeRellenar), nameof(TextoRellenar), nameof(AyudaRellenar));
    }
}
