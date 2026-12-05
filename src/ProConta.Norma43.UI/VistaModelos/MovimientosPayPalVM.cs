using System.Collections.ObjectModel;
using ProConta.Norma43.PayPal;
using ProConta.UI.Base.Formato;
using ProConta.UI.Base.Modelos;

namespace ProConta.Norma43.UI.VistaModelos;

/// <summary>Opción del filtro por tipo de movimiento de la vista previa de PayPal.</summary>
public sealed record OpcionGrupoPayPal(GrupoEventoPayPal? Grupo, string Texto)
{
    public override string ToString() => Texto;
}

/// <summary>
/// Vista previa de los movimientos de PayPal descargados (norma43/integracion-con-paypal, entrega 1): solo consulta, sin acciones contables.
/// Filtra por texto (contraparte, artículo, evento, importe, referencia) y por tipo de movimiento.
/// </summary>
public sealed class MovimientosPayPalVM : ModeloVista
{
    private string _texto = "";
    private OpcionGrupoPayPal _grupo;

    public MovimientosPayPalVM(IReadOnlyList<MovimientoPayPal> movimientos, ResultadoDescargaPayPal? descarga)
    {
        ArgumentNullException.ThrowIfNull(movimientos);
        Descarga = descarga;
        // Recarga (T0300 banco, T0700 tarjeta) que cubre cada pago, por el pago al que apunta.
        var recargas = movimientos.Where(m => EventosPayPal.EsRecarga(m.Evento) && m.IdReferencia is not null)
            .GroupBy(m => m.IdReferencia!).ToDictionary(g => g.Key, g => g.First());
        Todas = movimientos.Select(m => new FilaMovimientoPayPalVM(m, recargas.GetValueOrDefault(m.IdTransaccion))).ToList();
        Grupos =
        [
            new(null, "Todos los movimientos"), new(GrupoEventoPayPal.PagosYCobros, "Pagos y cobros"),
            new(GrupoEventoPayPal.BancoYTarjetas, "Recargas y retiradas (banco y tarjetas)"), new(GrupoEventoPayPal.Conversiones, "Conversiones de moneda"),
            new(GrupoEventoPayPal.DevolucionesYRetenciones, "Devoluciones y retenciones"), new(GrupoEventoPayPal.Otros, "Otros"),
        ];
        _grupo = Grupos[0];
        Filtrar();
    }

    public ResultadoDescargaPayPal? Descarga { get; }
    public IReadOnlyList<FilaMovimientoPayPalVM> Todas { get; }
    public ObservableCollection<FilaMovimientoPayPalVM> Filas { get; } = [];
    public IReadOnlyList<OpcionGrupoPayPal> Grupos { get; }

    public string Titulo => "Movimientos de PayPal descargados";

    public string Explicacion =>
        (Descarga is { } d ? $"Descarga {d.Texto}. " : "") +
        "Vista previa de lo que llega de PayPal, sin efecto en la contabilidad: aún no son líneas de extracto ni tienen asiento. " +
        "«Financiado con» dice cómo cubrió PayPal cada pago (cuenta bancaria, tarjeta o saldo): servirá para separar los de empresa.";

    public string TextoFiltro { get => _texto; set { if (Fijar(ref _texto, value ?? "")) Filtrar(); } }
    public OpcionGrupoPayPal Grupo { get => _grupo; set { if (Fijar(ref _grupo, value ?? Grupos[0])) Filtrar(); } }

    public bool SinMovimientos => Todas.Count == 0;
    public string Resumen => Todas.Count == 0 ? "Sin movimientos descargados"
        : Filas.Count == Todas.Count ? Formatos.Plural(Todas.Count, "movimiento", "movimientos")
        : $"{Formatos.Plural(Filas.Count, "movimiento", "movimientos")} de {Formatos.Recuento(Todas.Count)}";

    private void Filtrar()
    {
        var palabras = _texto.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        Filas.Clear();
        foreach (var f in Todas)
            if ((_grupo.Grupo is null || f.Grupo == _grupo.Grupo) && palabras.All(p => f.Busqueda.Contains(p, StringComparison.CurrentCultureIgnoreCase)))
                Filas.Add(f);
        Avisar(nameof(Resumen));
    }
}

/// <summary>Una fila de la vista previa de PayPal.</summary>
public sealed class FilaMovimientoPayPalVM(MovimientoPayPal m, MovimientoPayPal? recarga) : ModeloVista
{
    public MovimientoPayPal Datos { get; } = m;
    public DateTime Fecha => Datos.Fecha;
    public string Evento => EventosPayPal.Nombre(Datos.Evento);
    public GrupoEventoPayPal Grupo => EventosPayPal.Grupo(Datos.Evento);
    public string Contraparte => Datos.NombreContraparte ?? Datos.CorreoContraparte ?? "";
    public string AyudaContraparte => string.Join("\n", new[] { Datos.NombreContraparte, Datos.CorreoContraparte, Datos.Articulo, Datos.NumeroFactura is { } n ? $"Factura o pedido: {n}" : null }
        .Where(t => !string.IsNullOrWhiteSpace(t)));
    public string FechaTexto => Datos.Fecha.ToString("dd/MM/yyyy HH:mm", System.Globalization.CultureInfo.InvariantCulture);
    public decimal Importe => Datos.Importe;
    /// <summary>Importe en su moneda, sin símbolo (la moneda va en su columna).</summary>
    public string ImporteTexto => Datos.Importe.ToString("#,##0.00", Es);
    public string Moneda => Datos.Moneda;
    public decimal ImporteEurOrden => Datos.ImporteEur ?? decimal.MinValue;
    public string ImporteEur => Datos.ImporteEur is decimal e ? Formatos.Importe(e) : "";
    public string AyudaImporteEur => Datos.ImporteEur is not null ? Datos.Moneda == "EUR" ? "El mismo importe: ya es en euros" : "Importe de la conversión de moneda de PayPal"
        : "PayPal no hizo conversión de moneda (por ejemplo, lo cargó la tarjeta en su moneda): el importe en euros saldrá del extracto del banco o de la tarjeta";
    private static readonly System.Globalization.CultureInfo Es = System.Globalization.CultureInfo.GetCultureInfo("es-ES");
    public bool EsSalida => Datos.Importe < 0;
    public string Instrumento => string.Join(" · ", new[] { Datos.TipoInstrumento, Datos.SubtipoInstrumento }.Where(t => !string.IsNullOrWhiteSpace(t)).Distinct());
    public string Estado => Datos.Estado switch
    {
        "S" => "Completada", "P" => "Pendiente", "V" => "Anulada", "D" => "Denegada", "F" => "Reembolsada", null or "" => "", _ => Datos.Estado,
    };
    public string Articulo => Datos.Articulo ?? "";

    /// <summary>Cómo cubrió PayPal un pago: la recarga que apunta a él o, en un pago saliente sin ella, el saldo.</summary>
    public string FinanciadoCon => recarga?.Evento switch
    {
        "T0300" => recarga.ReferenciaBanco is { } r ? $"Cuenta bancaria · ref. {r}" : "Cuenta bancaria",
        "T0700" => "Tarjeta",
        _ => EsSalida && Grupo == GrupoEventoPayPal.PagosYCobros ? "Saldo de PayPal" : "",
    };

    public string AyudaFinanciadoCon => recarga?.Evento switch
    {
        "T0300" => "PayPal cargó este pago en la cuenta bancaria; la referencia es la del cargo en el extracto del banco",
        "T0700" => "PayPal cargó este pago en una tarjeta (el API no dice cuál)",
        _ => EsSalida && Grupo == GrupoEventoPayPal.PagosYCobros ? "No hay recarga desde el banco ni la tarjeta: se pagó con saldo de PayPal" : "",
    };

    public string Referencia => Datos.IdTransaccion;

    /// <summary>Texto en que busca el filtro; un pago también se encuentra por la referencia del banco de su recarga (la del cargo en el extracto).</summary>
    internal string Busqueda { get; } = string.Join(" ", m.IdTransaccion, m.IdReferencia, m.ReferenciaBanco, recarga?.ReferenciaBanco, m.NombreContraparte, m.CorreoContraparte, m.Articulo, m.NumeroFactura,
        m.Evento, EventosPayPal.Nombre(m.Evento), m.Moneda, m.TipoInstrumento, m.SubtipoInstrumento, Formatos.Importe(m.Importe),
        m.Importe.ToString(System.Globalization.CultureInfo.InvariantCulture), m.Fecha.ToString("dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture));
}
