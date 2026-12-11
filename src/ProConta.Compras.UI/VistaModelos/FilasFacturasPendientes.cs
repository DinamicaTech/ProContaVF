using ProConta.Compras.Recurrentes;
using ProConta.Norma43.FacturasPendientes;
using ProConta.UI.Base.Formato;
using ProConta.UI.Base.Modelos;

namespace ProConta.Compras.UI.VistaModelos;

/// <summary>
/// Una fila de Compras › Facturas pendientes (compras/facturas-pendientes-desde-banco 2026-12-11): un cargo del banco o un periodo de un proveedor
/// recurrente sin factura ni cargo. Lo común a las dos, para la tabla, los filtros y las vistas; la selección es la normal de Windows.
/// </summary>
public abstract class FilaPendienteVM(Action alMarcar) : ModeloVista, ProConta.UI.Base.Tablas.IFilaMarcable
{
    private bool _marcado;

    /// <summary>Identifica la fila entre recargas, para conservar la selección.</summary>
    public abstract string Clave { get; }
    public abstract string Origen { get; }
    public abstract DateTime FechaOrden { get; }
    public string Fecha => Formatos.Fecha(FechaOrden);
    /// <summary>Ejercicio de la fila: el de la línea N43 o el año del periodo esperado.</summary>
    public abstract int Ejercicio { get; }
    public abstract string Banco { get; }
    public abstract string Tipo { get; }
    public abstract string Emisor { get; }
    public abstract string Tercero { get; }
    public abstract int? IdTercero { get; }
    public abstract decimal ImporteOrden { get; }
    public string Importe => Formatos.Importe(ImporteOrden);
    public abstract SituacionFacturaBanco Situacion { get; }
    public abstract string SituacionTexto { get; }
    /// <summary>Puntos de la clasificación; en un periodo recurrente, -1 (no se puntúa).</summary>
    public abstract int Confianza { get; }
    public string ConfianzaTexto => Confianza < 0 ? "" : Confianza.ToString(Formatos.Cultura);
    public abstract string Pista { get; }
    public abstract string EstaEn { get; }
    public abstract string AyudaFila { get; }
    public abstract string DatosParaPedir { get; }

    /// <summary>Periodo recurrente de la fila: el suyo, o el que cubre el cargo del banco. Null si no hay.</summary>
    public abstract FacturaRecurrentePendiente? Recurrente { get; }

    /// <summary>Última factura de compra del proveedor (para su PDF y «Ver la última factura»), si se conoce.</summary>
    public abstract int? IdRegistroUltima { get; }
    public abstract string? TextoUltima { get; }

    public bool Marcado { get => _marcado; set { if (Fijar(ref _marcado, value)) alMarcar(); } }

    /// <summary>«Noviembre 2026».</summary>
    public static string TextoPeriodo(DateTime periodo)
    {
        var t = periodo.ToString("MMMM yyyy", Formatos.Cultura);
        return t.Length == 0 ? t : char.ToUpper(t[0], Formatos.Cultura) + t[1..];
    }

    /// <summary>Explicación del periodo recurrente, para el detalle y la ayuda de la fila.</summary>
    public static string ExplicarRecurrente(FacturaRecurrentePendiente r) =>
        $"{r.Proveedor} factura de forma {DetectorFacturasRecurrentes.Texto(r.Periodicidad).ToLowerInvariant()}" +
        (r.PeriodicidadFijada ? " (fijado en su ficha)" : "") +
        $": su última factura es del {Formatos.Fecha(r.FechaUltima)} ({Formatos.Importe(r.ImporteEstimado)}) y la de {TextoPeriodo(r.Periodo).ToLowerInvariant()} " +
        $"se esperaba el {Formatos.Fecha(r.FechaEsperada)} y no está registrada." +
        (r.Descartada ? " Marcada «No llegará»." : "");
}

/// <summary>Un cargo del banco sin contabilizar, en la 555 o pagado a un proveedor sin casar, con el periodo recurrente que cubre (si cubre alguno).</summary>
public sealed class FilaPendienteBancoVM(FacturaPendienteBanco datos, FacturaRecurrentePendiente? recurrente, Action alMarcar) : FilaPendienteVM(alMarcar)
{
    public FacturaPendienteBanco Datos { get; } = datos;
    public int IdLinea => Datos.Linea.Id;
    public override string Clave => "b" + Datos.Linea.Id.ToString(Formatos.Cultura);
    public override string Origen => "Banco";
    public override DateTime FechaOrden => Datos.Movimiento.Fecha;
    public override int Ejercicio => Datos.Linea.Ejercicio;
    public override string Banco => Datos.Linea.NombreBanco;
    public override string Tipo => Datos.Lectura.Tipo;
    public override string Emisor => Datos.Lectura.Emisor;
    public override string Tercero => Datos.Tercero?.Tercero.Nombre ?? "";
    public override int? IdTercero => Datos.Tercero?.Tercero.IdTercero;
    public override decimal ImporteOrden => Datos.Movimiento.Importe;
    public override SituacionFacturaBanco Situacion => Datos.Situacion;
    public override string SituacionTexto => ClasificacionFacturaBanco.Texto(Datos.Situacion) + (Recurrente is not null ? " · recurrente" : "");
    public override int Confianza => Datos.Clasificacion.Confianza;
    public override string Pista => Datos.Clasificacion.Principal?.Texto ?? "";
    public override string EstaEn => Datos.SituacionContable switch
    {
        SituacionContableBanco.EnProveedor => $"{Datos.Pago!.Subcuenta} sin casar",
        SituacionContableBanco.En555 => Datos.Linea.Destinos.FirstOrDefault()?.Cuenta ?? "555",
        _ => "Sin contabilizar",
    };
    public override FacturaRecurrentePendiente? Recurrente { get; } = recurrente;
    public override int? IdRegistroUltima => Datos.Ultima?.IdRegistro ?? Recurrente?.IdRegistroUltima;
    public override string? TextoUltima => Datos.Ultima?.Texto;
    public override string DatosParaPedir => Datos.DatosParaPedir;

    public override string AyudaFila => $"{Emisor} · {Importe} el {Fecha}: {SituacionTexto} ({Confianza} de 100). " +
        (Recurrente is { } r ? $"Es el cargo de la factura de {TextoPeriodo(r.Periodo).ToLowerInvariant()} de un proveedor recurrente. " : "") +
        "Clic derecho: acciones sobre lo seleccionado.";
}

/// <summary>Un periodo de un proveedor recurrente cuya factura no está registrada y sin cargo del banco que lo cubra (compras/facturas-recurrentes-pendientes).</summary>
public sealed class FilaRecurrenteVM(FacturaRecurrentePendiente datos, Action alMarcar) : FilaPendienteVM(alMarcar)
{
    public FacturaRecurrentePendiente Datos { get; } = datos;
    public override string Clave => $"r{Datos.IdProveedor}-{Datos.Periodo:yyyyMM}";
    public override string Origen => "Recurrente";
    public override DateTime FechaOrden => Datos.FechaEsperada;
    public override int Ejercicio => Datos.Periodo.Year;
    public override string Banco => "";
    public override string Tipo => "";
    public override string Emisor => Datos.Proveedor;
    public override string Tercero => Datos.Proveedor;
    public override int? IdTercero => Datos.IdTercero;
    public override decimal ImporteOrden => Datos.ImporteEstimado;
    public override SituacionFacturaBanco Situacion => Datos.Descartada ? SituacionFacturaBanco.NoNecesita : SituacionFacturaBanco.FaltaFactura;
    public override string SituacionTexto => (Datos.Descartada ? "No llegará" : ClasificacionFacturaBanco.Texto(SituacionFacturaBanco.FaltaFactura)) + " · recurrente";
    public override int Confianza => -1;
    public override string Pista =>
        $"{DetectorFacturasRecurrentes.Texto(Datos.Periodicidad)}: falta la de {TextoPeriodo(Datos.Periodo).ToLowerInvariant()} (última del {Formatos.Fecha(Datos.FechaUltima)})";
    public override string EstaEn => "Sin cargo en el banco";
    public override FacturaRecurrentePendiente? Recurrente => Datos;
    public override int? IdRegistroUltima => Datos.IdRegistroUltima;
    public override string? TextoUltima => $"{Formatos.Fecha(Datos.FechaUltima)} · {Formatos.Importe(Datos.ImporteEstimado)}";

    public override string DatosParaPedir =>
        $"Proveedor: {Datos.Proveedor}{Environment.NewLine}" +
        $"Factura de {TextoPeriodo(Datos.Periodo).ToLowerInvariant()} ({DetectorFacturasRecurrentes.Texto(Datos.Periodicidad).ToLowerInvariant()}), esperada el {Formatos.Fecha(Datos.FechaEsperada)}{Environment.NewLine}" +
        $"Importe aproximado: {Formatos.Importe(Datos.ImporteEstimado)} (el de la última, del {Formatos.Fecha(Datos.FechaUltima)})";

    public override string AyudaFila => ExplicarRecurrente(Datos) + (Datos.Descartada
        ? " Clic derecho › «Volver a esperarla» para que vuelva a contar."
        : " No hay ningún cargo del banco que la cubra. Clic derecho: acciones sobre lo seleccionado.");
}

/// <summary>
/// Cruce de los periodos recurrentes pendientes con los cargos del banco (compras/facturas-pendientes-desde-banco 2026-12-11), para no enseñar la
/// misma factura dos veces: cada periodo sin descartar se queda con el cargo más cercano a su fecha esperada del mismo tercero, a
/// <see cref="DiasMargen"/> días como mucho, que no sea «No necesita factura» ni lo tenga ya otro periodo. Los periodos sin cargo van sueltos.
/// </summary>
public static class CruceRecurrentesBanco
{
    public const int DiasMargen = 25;

    public static (IReadOnlyDictionary<int, FacturaRecurrentePendiente> PorLinea, IReadOnlyList<FacturaRecurrentePendiente> Sueltas) Cruzar(
        IReadOnlyList<FacturaPendienteBanco> banco, IReadOnlyList<FacturaRecurrentePendiente> recurrentes)
    {
        var porLinea = new Dictionary<int, FacturaRecurrentePendiente>();
        var sueltas = new List<FacturaRecurrentePendiente>();
        foreach (var r in recurrentes.OrderBy(r => r.FechaEsperada))
        {
            var cargo = r.Descartada ? null : banco
                .Where(b => b.Tercero?.Tercero.IdTercero == r.IdTercero && b.Situacion != SituacionFacturaBanco.NoNecesita && !porLinea.ContainsKey(b.Linea.Id))
                .Select(b => (b, Dias: Math.Abs((b.Movimiento.Fecha.Date - r.FechaEsperada.Date).TotalDays)))
                .Where(x => x.Dias <= DiasMargen)
                .OrderBy(x => x.Dias).Select(x => x.b).FirstOrDefault();
            if (cargo is null) sueltas.Add(r);
            else porLinea[cargo.Linea.Id] = r;
        }
        return (porLinea, sueltas);
    }
}
