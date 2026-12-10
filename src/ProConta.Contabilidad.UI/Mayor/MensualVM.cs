using ProConta.Contabilidad.Mayor;
using ProConta.UI.Base.Formato;
using ProConta.UI.Base.Modelos;

namespace ProConta.Contabilidad.UI.Mayor;

/// <summary>Una fila de la tabla de la vista mensual: un mes o, con el mes desplegado, uno de sus movimientos.</summary>
public sealed class FilaMensualVM
{
    private FilaMensualVM(MesMayor mes, MovimientoMensual? movimiento, bool cliente, bool desplegado)
    {
        Mes = mes;
        Movimiento = movimiento;
        Desplegado = desplegado;
        _cliente = cliente;
    }

    private readonly bool _cliente;

    public static FilaMensualVM DeMes(MesMayor mes, bool cliente, bool desplegado) => new(mes, null, cliente, desplegado);
    public static FilaMensualVM DeMovimiento(MesMayor mes, MovimientoMensual m, bool cliente) => new(mes, m, cliente, false);

    public MesMayor Mes { get; }
    public MovimientoMensual? Movimiento { get; }
    public bool EsMes => Movimiento is null;
    public bool EsMovimiento => Movimiento is not null;
    public bool Desplegado { get; }
    public bool TieneMovimientos => EsMes && Mes.Movimientos.Count > 0;
    public string Pinza => !TieneMovimientos ? "" : Desplegado ? "▾" : "▸";
    public string CabeceraAnio => Mes.Mes.Year.ToString();

    public string TextoMes => Movimiento is { } m ? Formatos.Fecha(m.Apunte.Fecha) : CalculadoraMensual.NombreMes(Mes.Mes, mayuscula: true);

    public string Factura => Movimiento is { } m
        ? m.Apunte.Documento?.Trim() ?? ""
        : Mes.Facturas.Count switch { 0 => "", 1 => Mes.Facturas[0], _ => $"{Mes.Facturas[0]} +{Mes.Facturas.Count - 1}" };

    public string AyudaFactura => EsMes && Mes.Facturas.Count > 1 ? "Facturas del mes: " + string.Join(", ", Mes.Facturas) : "";

    public string Concepto => Movimiento is { } m
        ? m.Apunte.Concepto ?? ""
        : Mes.Estado == EstadoMes.SinFactura ? "No hay factura de este mes" : Formatos.Plural(Mes.Movimientos.Count, "movimiento", "movimientos");

    public string Facturado => Movimiento is { } m
        ? m.Tipo == TipoMovimientoMes.Factura ? Formatos.Importe(m.Importe) : ""
        : Mes.Estado == EstadoMes.SinFactura ? "" : Formatos.Importe(Mes.Facturado);

    /// <summary>Cobrado o pagado; en un movimiento, el cobro en positivo y la devolución en negativo.</summary>
    public string Cobrado => Movimiento is { } m
        ? m.Tipo == TipoMovimientoMes.Factura ? "" : Formatos.Importe(-m.Importe)
        : Mes.Estado == EstadoMes.SinFactura ? "" : Formatos.Importe(Mes.Cobrado);

    public string Devoluciones => EsMes && Mes.Devoluciones > 0 ? Mes.Devoluciones.ToString() : "";
    public string AyudaDevoluciones => EsMes && Mes.Devoluciones > 0
        ? $"{Formatos.Plural(Mes.Devoluciones, "recibo devuelto", "recibos devueltos")} por {Formatos.Importe(Mes.Devuelto)}; ya están descontados de «{(_cliente ? "Cobrado" : "Pagado")}»"
        : "";

    public string Pendiente => EsMes && Mes.Estado != EstadoMes.SinFactura ? Formatos.Importe(Mes.Pendiente) : "";
    public bool HayPendiente => EsMes && Mes.EsIncidencia && Mes.Estado != EstadoMes.SinFactura;

    /// <summary>Clave del color del estado: ok, pend, parcial, demas, sinfactura; vacío en los movimientos.</summary>
    public string EstadoClave => EsMovimiento ? "" : MensualVM.Clave(Mes.Estado);

    public string Estado => Movimiento is { } m
        ? m.Tipo switch
        {
            TipoMovimientoMes.Factura => m.Importe < 0 ? "Abono" : "Factura",
            TipoMovimientoMes.Cobro => _cliente ? "Cobro" : "Pago",
            TipoMovimientoMes.Devolucion => "Devolución",
            _ => "Ajuste"
        }
        : MensualVM.Texto(Mes.Estado, _cliente);

    public string UltimoCobro => EsMes && Mes.UltimoCobro is { } u
        ? Formatos.Fecha(u) + (Mes.DiasUltimoCobro is > 31 and var d ? $" · {d} días" : "")
        : "";

    public string AyudaUltimoCobro => EsMes && Mes.DiasUltimoCobro is > 31 and var d
        ? $"El último {(_cliente ? "cobro" : "pago")} llegó {d} días después de la fecha de la factura"
        : "";
}

/// <summary>Un movimiento sin mes de la tabla de abajo.</summary>
public sealed class FilaSinMesVM(MovimientoMensual m)
{
    public MovimientoMensual Movimiento { get; } = m;
    public ApunteMayor Apunte => Movimiento.Apunte;
    public DateTime Fecha => Apunte.Fecha;
    public int Asiento => Apunte.IdAsiento;
    public string Concepto => Apunte.Concepto ?? "";
    public string Documento => Apunte.Documento?.Trim() ?? "";
    /// <summary>Notas del apunte: en los movimientos del banco, la descripción de la línea N43.</summary>
    public string Notas => Apunte.Notas ?? "";
    public decimal Debe => Apunte.Debe;
    public decimal Haber => Apunte.Haber;
    public string Motivo => Movimiento.Motivo ?? "";
    public bool TienePropuesta => Movimiento.MesPropuesto is not null;
    public string TextoAsignar => Movimiento.MesPropuesto is { } mes ? $"Asignar a {CalculadoraMensual.NombreMes(mes)}" : "";
    public string AyudaAsignar => Movimiento.MesPropuesto is { } mes
        ? $"Pone a este movimiento el número de la factura de {CalculadoraMensual.NombreMes(mes)} ({Movimiento.NumeroPropuesto}), como «Asignar número de factura…», y queda marcado como puesto a mano. Es solo una propuesta: nada se asigna solo."
        : "";
}

/// <summary>Un mes pendiente del resumen para reclamar.</summary>
public sealed record PendienteMesVM(DateTime Mes, string Texto, string Ayuda);

/// <summary>Un mes del calendario de un año.</summary>
public sealed record CeldaMesVM(DateTime Mes, string Texto, string Clave, string Ayuda);

/// <summary>Un año del calendario, con sus doce meses.</summary>
public sealed record AnioCalendarioVM(int Anio, IReadOnlyList<CeldaMesVM> Meses);

/// <summary>
/// Vista «Mensual» del Mayor en pantalla (contabilidad/mayor/vista-mensual): el resumen para reclamar, el calendario, la tabla de
/// meses con sus movimientos desplegables y la tabla de movimientos sin mes. El cálculo es de <see cref="CalculadoraMensual"/>.
/// </summary>
public sealed class MensualVM : ModeloVista
{
    private readonly HashSet<DateTime> _desplegados = [];
    private bool _soloIncidencias;
    private string _nombre = "";

    public ResultadoMensual Resultado { get; private set; } = ResultadoMensual.NoAplicable(CalculadoraMensual.PorQueUnaSubcuenta);
    public IReadOnlyList<FilaMensualVM> Filas { get; private set; } = [];
    public IReadOnlyList<FilaSinMesVM> SinMes { get; private set; } = [];
    public IReadOnlyList<PendienteMesVM> Pendientes { get; private set; } = [];
    public IReadOnlyList<AnioCalendarioVM> Calendario { get; private set; } = [];

    public bool Aplicable => Resultado.Aplicable;
    public string? PorQueNo => Resultado.PorQueNo;
    public bool EsCliente => Resultado.EsCliente;
    public string TituloCobrado => EsCliente ? "Cobrado" : "Pagado";
    public string TituloUltimoCobro => EsCliente ? "Último cobro" : "Último pago";

    public static string Clave(EstadoMes e) => e switch
    {
        EstadoMes.AlDia => "ok", EstadoMes.Pendiente => "pend", EstadoMes.Parcial => "parcial", EstadoMes.DeMas => "demas", _ => "sinfactura"
    };

    public static string Texto(EstadoMes e, bool cliente) => e switch
    {
        EstadoMes.AlDia => cliente ? "Cobrado" : "Pagado",
        EstadoMes.Pendiente => "Pendiente",
        EstadoMes.Parcial => "Parcial",
        EstadoMes.DeMas => cliente ? "Cobrado de más" : "Pagado de más",
        _ => "Sin factura"
    };

    /// <summary>Titular del resumen: cuántos meses hay que reclamar (o pagar) y cuánto suman.</summary>
    public string Titular
    {
        get
        {
            var p = Resultado.PorReclamar;
            var total = Formatos.Importe(p.Sum(m => m.Pendiente));
            if (p.Count == 0) return EsCliente ? "No hay meses pendientes de cobro" : "No hay meses pendientes de pago";
            if (EsCliente) return p.Count == 1 ? $"Está pendiente 1 mes · {total}" : $"Están pendientes {p.Count} meses · {total}";
            return p.Count == 1 ? $"Hay 1 mes pendiente de pago · {total}" : $"Hay {p.Count} meses pendientes de pago · {total}";
        }
    }

    public bool HayPendientes => Resultado.PorReclamar.Count > 0;

    /// <summary>Lo que no es pendiente pero conviene mirar: meses cobrados de más, sin factura y movimientos sin mes.</summary>
    public string Otros
    {
        get
        {
            var partes = new List<string>();
            var deMas = Resultado.Meses.Count(m => m.Estado == EstadoMes.DeMas);
            var sinFactura = Resultado.Meses.Count(m => m.Estado == EstadoMes.SinFactura);
            if (deMas > 0) partes.Add(Formatos.Plural(deMas, "mes", "meses") + (EsCliente ? " cobrado" : " pagado") + (deMas == 1 ? "" : "s") + " de más");
            if (sinFactura > 0) partes.Add(Formatos.Plural(sinFactura, "mes", "meses") + " sin factura");
            if (Resultado.SinMes.Count > 0) partes.Add(Formatos.Plural(Resultado.SinMes.Count, "movimiento", "movimientos") + " sin mes");
            return partes.Count == 0 ? "" : "Además: " + string.Join(" · ", partes);
        }
    }

    public int Incidencias => Resultado.Meses.Count(m => m.EsIncidencia);
    public string TextoTodos => $"Todos los meses ({Resultado.Meses.Count})";
    public string TextoSoloIncidencias => $"Solo incidencias ({Incidencias})";
    public bool Todos => !_soloIncidencias;

    public bool SoloIncidencias
    {
        get => _soloIncidencias;
        set { if (Fijar(ref _soloIncidencias, value)) { Avisar(nameof(Todos)); PonerFilas(); } }
    }

    public bool HaySinMes => SinMes.Count > 0;
    public string TituloSinMes => $"Movimientos sin mes ({SinMes.Count}) · neto {Formatos.Importe(Resultado.SinMesNeto)}";
    public bool NingunMes => Aplicable && Filas.Count == 0;
    public string TextoNingunMes => Resultado.Meses.Count == 0
        ? "Esta subcuenta no tiene facturas con número en los ejercicios de la vista. Numera sus facturas («Numerar facturas…») o elige más ejercicios."
        : "Todos los meses están al día: no hay incidencias. Cambia a «Todos los meses» para verlos.";

    /// <summary>Cuadre de la vista: lo pendiente por meses más lo que no tiene mes es el saldo de la subcuenta.</summary>
    public string TextoCuadre =>
        $"Pendiente por meses {Formatos.Importe(Resultado.Pendiente)} + movimientos sin mes {Formatos.Importe(Resultado.SinMesNeto)} = saldo de la subcuenta {Formatos.Importe(Resultado.Saldo)}";

    public string AyudaCuadre => "Comprobación: la suma del pendiente de todos los meses más el neto de los movimientos sin mes es el saldo del Mayor de la subcuenta en los ejercicios de la vista "
                                 + (EsCliente ? "(deudor)." : "(acreedor).");

    public void Poner(ResultadoMensual resultado, string nombre)
    {
        Resultado = resultado;
        _nombre = nombre;
        var meses = resultado.Meses.Select(m => m.Mes).ToHashSet();
        _desplegados.RemoveWhere(m => !meses.Contains(m));
        Pendientes = resultado.PorReclamar.Select(m => new PendienteMesVM(m.Mes,
            $"{CalculadoraMensual.NombreMes(m.Mes, mayuscula: true)} · {Formatos.Importe(m.Pendiente)}",
            $"{Texto(m.Estado, resultado.EsCliente)}: facturado {Formatos.Importe(m.Facturado)}, {(resultado.EsCliente ? "cobrado" : "pagado")} {Formatos.Importe(m.Cobrado)}"
            + (m.Facturas.Count > 0 ? $" · factura {string.Join(", ", m.Facturas)}" : "") + ". Clic: ir al mes en la tabla")).ToList();
        var porMes = resultado.Meses.ToDictionary(m => m.Mes);
        Calendario = resultado.Meses.Select(m => m.Mes.Year).Distinct().OrderBy(a => a).Select(anio => new AnioCalendarioVM(anio,
            Enumerable.Range(1, 12).Select(n =>
            {
                var mes = new DateTime(anio, n, 1);
                var corto = mes.ToString("MMM", CalculadoraMensual.Cultura).TrimEnd('.');
                corto = char.ToUpper(corto[0], CalculadoraMensual.Cultura) + corto[1..];
                return porMes.TryGetValue(mes, out var x)
                    ? new CeldaMesVM(mes, corto, Clave(x.Estado), $"{CalculadoraMensual.NombreMes(mes, mayuscula: true)}: {Texto(x.Estado, resultado.EsCliente)}"
                        + (x.Estado is EstadoMes.AlDia or EstadoMes.SinFactura ? "" : $" · pendiente {Formatos.Importe(x.Pendiente)}") + ". Clic: ir al mes en la tabla")
                    : new CeldaMesVM(mes, corto, "", $"{CalculadoraMensual.NombreMes(mes, mayuscula: true)}: fuera del periodo con facturas");
            }).ToList())).ToList();
        SinMes = resultado.SinMes.Select(m => new FilaSinMesVM(m)).ToList();
        PonerFilas();
        Avisar(nameof(Resultado), nameof(Aplicable), nameof(PorQueNo), nameof(EsCliente), nameof(TituloCobrado), nameof(TituloUltimoCobro), nameof(Titular), nameof(HayPendientes),
            nameof(Otros), nameof(Incidencias), nameof(TextoTodos), nameof(TextoSoloIncidencias), nameof(Pendientes), nameof(Calendario), nameof(SinMes), nameof(HaySinMes),
            nameof(TituloSinMes), nameof(TextoCuadre), nameof(AyudaCuadre));
    }

    private void PonerFilas()
    {
        var filas = new List<FilaMensualVM>();
        foreach (var m in Resultado.Meses.Where(m => !_soloIncidencias || m.EsIncidencia))
        {
            var desplegado = _desplegados.Contains(m.Mes) && m.Movimientos.Count > 0;
            filas.Add(FilaMensualVM.DeMes(m, Resultado.EsCliente, desplegado));
            if (desplegado) filas.AddRange(m.Movimientos.Select(x => FilaMensualVM.DeMovimiento(m, x, Resultado.EsCliente)));
        }
        Filas = filas;
        Avisar(nameof(Filas), nameof(NingunMes), nameof(TextoNingunMes));
    }

    /// <summary>Despliega o pliega los movimientos de un mes.</summary>
    public void Alternar(DateTime mes)
    {
        if (!_desplegados.Remove(mes)) _desplegados.Add(mes);
        PonerFilas();
    }

    /// <summary>Deja a la vista un mes (del calendario o del resumen): si el filtro lo oculta, vuelve a «Todos los meses».</summary>
    public FilaMensualVM? Mostrar(DateTime mes)
    {
        if (!Resultado.Meses.Any(m => m.Mes == mes)) return null;
        if (_soloIncidencias && !Filas.Any(f => f.EsMes && f.Mes.Mes == mes)) SoloIncidencias = false;
        return Filas.FirstOrDefault(f => f.EsMes && f.Mes.Mes == mes);
    }

    /// <summary>Texto de los meses pendientes para pegar en un correo (o el de un solo mes); vacío si no hay nada pendiente.</summary>
    public string TextoReclamar(DateTime? soloMes = null) => Resultado.TextoReclamar(_nombre, DateTime.Today, soloMes);
}
