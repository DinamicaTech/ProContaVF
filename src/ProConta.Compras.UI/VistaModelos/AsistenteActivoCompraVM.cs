using ProConta.Activos;
using ProConta.Activos.Gestion;
using ProConta.UI.Base.Comandos;
using ProConta.UI.Base.Formato;
using ProConta.UI.Base.Modelos;

namespace ProConta.Compras.UI.VistaModelos;

/// <summary>
/// Asistente de «¿Es activo?» de la ficha de compra (activos/alta-desde-compra 2026-12-09), en tres pasos: qué es (activo nuevo, mejora de uno que ya
/// tengo o no es un activo), los datos y la revisión. La confirmación la hace la pantalla con <see cref="Confirmar"/>; aquí solo se valida y se resume.
/// </summary>
public sealed class AsistenteActivoCompraVM : ModeloVista
{
    private int _paso = 1;
    private QueEsLaCompra _queEs = QueEsLaCompra.ActivoNuevo;
    private TipoActivo? _tipo;
    private CentroParaActivo? _centro;
    private ActivoParaMejora? _mejora;
    private string _codigo, _nombre, _fecha, _coste, _porcentaje = "", _error = "";
    private bool _propias, _ocupado;

    public AsistenteActivoCompraVM(string rotuloFactura, IReadOnlyList<TipoActivo> tipos, IReadOnlyList<CentroParaActivo> centros, IReadOnlyList<ActivoParaMejora> activos,
        string nombre, DateTime? fecha, decimal coste, int? idCentro, string? cuenta)
    {
        RotuloFactura = rotuloFactura;
        // Los inmuebles, las inversiones financieras y las cuentas corrientes tienen su propia alta (Activos › Nuevo activo).
        Tipos = [.. tipos.Where(t => !t.EsInmueble && !t.EsInversion && !t.EsCuentaCorriente)];
        Centros = [.. centros.Where(c => c.EsImputable && c.EstaActivo)];
        Activos = activos;
        _nombre = nombre.Length <= ReglasFichaActivo.LongitudNombre ? nombre : nombre[..ReglasFichaActivo.LongitudNombre];
        _codigo = CodigoDe(nombre);
        _fecha = fecha is { } f ? Formatos.Fecha(f) : "";
        _coste = Formatos.Importe(coste);
        _centro = Centros.FirstOrDefault(c => c.IdCentroCoste == idCentro);
        _tipo = TipoDeCuenta(Tipos, cuenta) ?? Tipos.FirstOrDefault(t => t.Codigo == TiposActivoPgc.Informatica) ?? Tipos.FirstOrDefault();
        _porcentaje = _tipo is { } t ? Porcentaje(t.PorcentajeHabitual) : "";
        SiguienteCommand = new ComandoDelegado(_ => Siguiente(), _ => _paso < 3 && !_ocupado);
        AnteriorCommand = new ComandoDelegado(_ => { if (_paso > 1) { Paso--; Error = ""; } }, _ => _paso > 1 && !_ocupado);
    }

    public string RotuloFactura { get; }
    public IReadOnlyList<TipoActivo> Tipos { get; }
    public IReadOnlyList<CentroParaActivo> Centros { get; }
    public IReadOnlyList<ActivoParaMejora> Activos { get; }

    /// <summary>Paso del asistente: 1 qué es, 2 datos, 3 revisión.</summary>
    public int Paso
    {
        get => _paso;
        private set
        {
            if (Fijar(ref _paso, value))
                Avisar(nameof(EsPaso1), nameof(EsPaso2), nameof(EsPaso3), nameof(TituloPaso), nameof(Resumen), nameof(TextoBotonFinal), nameof(EsPaso2Nuevo), nameof(EsPaso2Mejora));
        }
    }

    public bool EsPaso1 => _paso == 1;
    public bool EsPaso2 => _paso == 2;
    public bool EsPaso3 => _paso == 3;
    public bool EsPaso2Nuevo => _paso == 2 && _queEs == QueEsLaCompra.ActivoNuevo;
    public bool EsPaso2Mejora => _paso == 2 && _queEs == QueEsLaCompra.Mejora;
    public string TituloPaso => _paso switch { 1 => "1 de 3 · ¿Qué es esta compra?", 2 => "2 de 3 · Datos", _ => "3 de 3 · Revisión" };

    public QueEsLaCompra QueEs { get => _queEs; set { if (Fijar(ref _queEs, value)) Avisar(nameof(EsNuevo), nameof(EsMejora), nameof(EsNoActivo), nameof(TextoBotonFinal)); } }
    public bool EsNuevo { get => _queEs == QueEsLaCompra.ActivoNuevo; set { if (value) QueEs = QueEsLaCompra.ActivoNuevo; } }
    public bool EsMejora { get => _queEs == QueEsLaCompra.Mejora; set { if (value) QueEs = QueEsLaCompra.Mejora; } }
    public bool EsNoActivo { get => _queEs == QueEsLaCompra.NoEsActivo; set { if (value) QueEs = QueEsLaCompra.NoEsActivo; } }

    public TipoActivo? Tipo
    {
        get => _tipo;
        set { if (Fijar(ref _tipo, value) && value is not null) { _porcentaje = Porcentaje(value.PorcentajeHabitual); Avisar(nameof(PorcentajeAnual), nameof(Vida)); } }
    }
    public string Codigo { get => _codigo; set => Fijar(ref _codigo, (value ?? "").Trim()); }
    public string Nombre { get => _nombre; set => Fijar(ref _nombre, value ?? ""); }
    public string FechaCompra { get => _fecha; set => Fijar(ref _fecha, value ?? ""); }
    public string Coste { get => _coste; set => Fijar(ref _coste, value ?? ""); }
    public CentroParaActivo? Centro { get => _centro; set => Fijar(ref _centro, value); }
    public string PorcentajeAnual { get => _porcentaje; set { if (Fijar(ref _porcentaje, value ?? "")) Avisar(nameof(Vida)); } }
    public string Vida => Texto.LeerDecimal(_porcentaje.Replace("%", "")) is { } p and > 0m ? $"Vida útil: {ReglasFichaActivo.VidaUtilMeses(p / 100m)} meses" : "";
    /// <summary>Subcuentas propias del activo (2170001 …) o las comunes del tipo (2170000, 2817000, 6817000), que es lo habitual en lo pequeño.</summary>
    public bool SubcuentasPropias { get => _propias; set { if (Fijar(ref _propias, value)) Avisar(nameof(SubcuentasComunes)); } }
    public bool SubcuentasComunes { get => !_propias; set => SubcuentasPropias = !value; }
    public ActivoParaMejora? ActivoMejora { get => _mejora; set => Fijar(ref _mejora, value); }

    public string Error { get => _error; private set { if (Fijar(ref _error, value ?? "")) Avisar(nameof(HayError)); } }
    public bool HayError => _error.Length > 0;
    public bool Ocupado { get => _ocupado; set => Fijar(ref _ocupado, value); }

    public System.Windows.Input.ICommand SiguienteCommand { get; }
    public System.Windows.Input.ICommand AnteriorCommand { get; }

    public string TextoBotonFinal => _queEs switch
    {
        QueEsLaCompra.NoEsActivo => "No es un activo",
        QueEsLaCompra.Mejora => "Enlazar al activo",
        _ => "Crear el activo"
    };

    /// <summary>Lo que se va a hacer, en el paso de revisión.</summary>
    public string Resumen => _queEs switch
    {
        QueEsLaCompra.NoEsActivo => "La casilla «¿Es activo?» se desmarca y la factura se queda en su cuenta de gasto.",
        QueEsLaCompra.Mejora => _mejora is { } m
            ? $"La factura {RotuloFactura} va a la subcuenta de valor del activo {m.Texto}. El activo no se da de alta otra vez; revisa su coste y su plan en Activos si la mejora alarga su vida útil."
            : "",
        _ => $"Se da de alta el activo «{_codigo}» ({_nombre}), de tipo {_tipo?.Nombre}, comprado el {_fecha} por {_coste} €, en el centro {_centro?.Texto}.\n" +
             $"Se amortiza un {_porcentaje} al año desde el {_fecha}{(Vida.Length > 0 ? $" ({Vida.ToLowerInvariant()})" : "")}.\n" +
             (_propias ? "Se le crean sus propias subcuentas de valor, amortización acumulada y gasto." : "Usa las subcuentas comunes del tipo (si no existen, se crean).") +
             "\nLa factura toma como cuenta la subcuenta de valor del activo. Si desmarcas «¿Es activo?» antes de amortizarlo, se deshace todo."
    };

    /// <summary>Lo pone la pantalla: hace lo elegido y devuelve el error que se enseña o null.</summary>
    public Func<AsistenteActivoCompraVM, Task<string?>>? Confirmar { get; set; }

    private void Siguiente()
    {
        Error = ValidarPaso() ?? "";
        if (Error.Length > 0) return;
        // «No es un activo» no tiene datos: va directo a la revisión.
        Paso = _paso == 1 && _queEs == QueEsLaCompra.NoEsActivo ? 3 : _paso + 1;
    }

    /// <summary>Qué falta en el paso actual (qué pasa y qué hacer), o null.</summary>
    public string? ValidarPaso()
    {
        if (_paso != 2) return null;
        if (_queEs == QueEsLaCompra.Mejora)
            return _mejora is null ? (Activos.Count == 0 ? "No hay activos dados de alta: vuelve atrás y elige «Activo nuevo»." : "Elige el activo que mejora esta compra.") : null;
        if (_tipo is null) return "Elige el tipo de activo: de él salen sus subcuentas y su % de amortización.";
        if (_codigo.Length == 0) return "Escribe un código corto para el activo (por ejemplo «PortatilJuan»): es único en la empresa.";
        if (_codigo.Length > ReglasFichaActivo.LongitudCodigo) return $"El código tiene {_codigo.Length} caracteres y caben {ReglasFichaActivo.LongitudCodigo}: acórtalo.";
        if (_nombre.Trim().Length == 0) return "Escribe el nombre del activo: se usa en el nombre de sus subcuentas.";
        if (Texto.LeerFechaHora(_fecha) is null) return "Escribe la fecha de compra como día/mes/año (por ejemplo 1/3/2027): desde ella se amortiza.";
        if (Texto.LeerDecimal(_coste) is not { } c || c <= 0m) return "Escribe el coste (la base de la factura, sin el IVA deducible).";
        if (_centro is null) return "Elige el centro de coste del activo: en él se apuntan su amortización y sus gastos.";
        if (Texto.LeerDecimal(_porcentaje.Replace("%", "")) is not { } p || p <= 0m || p > 100m)
            return "Escribe el % de amortización anual, entre 0 y 100 (25 en equipos informáticos, 10 en mobiliario).";
        return null;
    }

    /// <summary>Los datos del alta (paso 2 de «Activo nuevo» ya validado).</summary>
    public DatosActivoCompra Datos(int idRegistro) => new(_tipo!.IdTipoActivo, _tipo.Codigo, _codigo, _nombre.Trim(), Texto.LeerFechaHora(_fecha)!.Value.Date,
        Texto.LeerDecimal(_coste) ?? 0m, _centro?.IdCentroCoste, (Texto.LeerDecimal(_porcentaje.Replace("%", "")) ?? 0m) / 100m, _propias, idRegistro, RotuloFactura);

    /// <summary>Pulsa el botón final: lo hace la pantalla; si falla, el error se queda a la vista y el asistente sigue abierto. True si terminó.</summary>
    public async Task<bool> TerminarAsync()
    {
        if (Confirmar is null || _ocupado) return false;
        Ocupado = true;
        try
        {
            var fallo = await Confirmar(this);
            Error = fallo ?? "";
            return fallo is null;
        }
        finally
        {
            Ocupado = false;
        }
    }

    private static string Porcentaje(decimal tantoPorUno) => (tantoPorUno * 100m).ToString("0.##", Formatos.Cultura) + " %";

    /// <summary>El tipo cuya plantilla empieza por la cuenta elegida (217 → informática, 216 → mobiliario).</summary>
    private static TipoActivo? TipoDeCuenta(IReadOnlyList<TipoActivo> tipos, string? cuenta) => cuenta is { Length: >= 3 } c
        ? tipos.FirstOrDefault(t => (t.Codigo == TiposActivoPgc.Informatica && c.StartsWith("217", StringComparison.Ordinal))
            || (t.Codigo == TiposActivoPgc.Mobiliario && c.StartsWith("216", StringComparison.Ordinal)))
        : null;

    /// <summary>Código propuesto: el nombre sin espacios ni «/», a la longitud del código.</summary>
    public static string CodigoDe(string nombre)
    {
        var c = string.Concat((nombre ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries)).Replace("/", "-");
        return c.Length <= 20 ? c : c[..20];
    }
}
