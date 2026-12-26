using System.Globalization;
using ProConta.Inicio.Salud;
using ProConta.Norma43.Importacion;
using static ProConta.Inicio.Salud.CalendarioFiscal;

namespace ProConta.Inicio.CierreMensual;

/// <summary>Cuenta bancaria de la sociedad para el cierre mensual: su cuenta contable, si está activa y si es virtual.</summary>
public sealed record BancoCierre(int IdCuentaBancaria, string Nombre, string? Cuenta, bool Activa, bool Virtual);

/// <summary>Algo pendiente con fecha (una factura, un vencimiento, una remesa…), con el texto que lo identifica para el operador.</summary>
public sealed record PendienteCierre(DateTime Fecha, string Texto, decimal? Importe = null);

/// <summary>
/// Lo leído para calcular la lista de un ejercicio, en crudo: las filas de «Estado de los periodos» de la Salud de Inicio que se reutilizan,
/// los extractos y bancos, lo pendiente con su fecha, los avisos graves con fecha, los modelos, y lo guardado del cierre (notas, revisiones y
/// asientos cambiados después). <see cref="Errores"/>: los puntos que no se han podido leer, con el motivo.
/// </summary>
public sealed record DatosCierreMensual(int Ejercicio, DateTime Hoy)
{
    public IReadOnlyList<FilaPeriodos> Filas { get; init; } = [];
    public IReadOnlyDictionary<PuntoCierre, string> Errores { get; init; } = new Dictionary<PuntoCierre, string>();
    public IReadOnlyList<BancoCierre> Bancos { get; init; } = [];
    public IReadOnlyList<TramoExtractoN43> Tramos { get; init; } = [];
    /// <summary>Saldo contable (debe − haber) de la cuenta de cada banco al final del día del último extracto de cada mes (ver <see cref="CalculoCierreMensual.Cortes"/>).</summary>
    public IReadOnlyDictionary<(int IdCuentaBancaria, DateTime Fecha), decimal> SaldosContables { get; init; } = new Dictionary<(int, DateTime), decimal>();
    /// <summary>Cargos de remesa sin explotar y remesas SEPA sin casar con el banco.</summary>
    public IReadOnlyList<PendienteCierre> Remesas { get; init; } = [];
    /// <summary>Fechas de todos los cargos de remesa y remesas SEPA (para saber en qué meses toca el punto).</summary>
    public IReadOnlyList<DateTime> FechasRemesas { get; init; } = [];
    public IReadOnlyList<PendienteCierre> Compras { get; init; } = [];
    public IReadOnlyList<PendienteCierre> Recurrentes { get; init; } = [];
    public IReadOnlyList<PendienteCierre> Programadas { get; init; } = [];
    public IReadOnlyList<PendienteCierre> Correos { get; init; } = [];
    /// <summary>Ventas por facturar pendientes con fecha de cada mes (1 a 12).</summary>
    public IReadOnlyDictionary<int, VentasPendientes> Reservas { get; init; } = new Dictionary<int, VentasPendientes>();
    public IReadOnlyList<PendienteCierre> Comisiones { get; init; } = [];
    public IReadOnlyList<AsientoDescuadrado> Descuadrados { get; init; } = [];
    public IReadOnlyList<BancoSalud> BancosSalud { get; init; } = [];
    public ModelosInicio Modelos { get; init; } = ModelosInicio.PorDefecto;
    public IReadOnlyList<NotaPunto> Notas { get; init; } = [];
    public IReadOnlyList<RevisionMes> Revisiones { get; init; } = [];
    public IReadOnlyList<AsientoCambiado> Cambios { get; init; } = [];
}

/// <summary>
/// Cálculo de la lista del cierre mensual (contabilidad/procesos/cierre-mensual 2026-12-26): puro, sin BD. Cada punto de cada mes sale hecho, en
/// falta con su detalle, dado por bueno con su nota, en curso o «no toca». Un mes futuro no toca; en el mes en curso lo que toca sale «en curso»;
/// los dos puntos de fin de trimestre solo tocan en marzo, junio, septiembre y diciembre. La nota de un punto solo vale en su mes y solo cuenta
/// si el punto está en falta.
/// </summary>
public static class CalculoCierreMensual
{
    private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-ES");

    public static ListaCierreMensual Calcular(string idSociedad, DatosCierreMensual d) =>
        new(idSociedad, d.Ejercicio, d.Hoy.Date, Enumerable.Range(1, 12).Select(m => Mes(d, m)).ToList());

    public static MesCierre Mes(DatosCierreMensual d, int mes)
    {
        var hoy = d.Hoy.Date;
        var inicio = new DateTime(d.Ejercicio, mes, 1);
        var fin = inicio.AddMonths(1).AddDays(-1);
        var empezado = inicio <= hoy;
        var terminado = fin < hoy;
        var puntos = CatalogoPuntosCierre.Todos.Select(def =>
        {
            if (def.SoloFinDeTrimestre && mes % 3 != 0)
                return new PuntoMes(def, EstadoPunto.NoToca, $"Solo toca en el último mes de cada trimestre ({RevisionPlazosIva.Mes(mes / 3 * 3 + 3)}).");
            if (!empezado) return new PuntoMes(def, EstadoPunto.NoToca, "Todavía no toca: el mes no ha empezado.");
            PuntoMes p;
            if (d.Errores.TryGetValue(def.Punto, out var error))
                p = new PuntoMes(def, EstadoPunto.Falta, $"No he podido comprobarlo: {error} Pulsa «Actualizar»; si sigue fallando, mira Configuración › Registro de errores.");
            else p = Punto(d, def, mes, inicio, fin);
            if (!terminado && p.Estado != EstadoPunto.NoToca)
                return p with { Estado = EstadoPunto.EnCurso, Detalle = $"El mes está en curso. Hasta hoy: {Minuscula(p.Detalle)}" };
            if (p.Estado == EstadoPunto.Falta && d.Notas.FirstOrDefault(n => n.Mes == mes && n.Punto == def.Clave) is { } nota)
                return p with { Estado = EstadoPunto.DadoPorBueno, Nota = nota };
            return p;
        }).ToList();
        var revision = d.Revisiones.FirstOrDefault(r => r.Mes == mes);
        var cambios = revision is null ? [] : d.Cambios.Where(c => c.FechaContable.Month == mes && c.FechaContable.Year == d.Ejercicio).OrderBy(c => c.FechaHora).ToList();
        return new MesCierre(d.Ejercicio, mes, puntos, terminado, empezado, revision, cambios);
    }

    private static string Minuscula(string s) => s.Length > 1 && char.IsUpper(s[0]) && !char.IsUpper(s[1]) ? char.ToLower(s[0], Es) + s[1..] : s;

    private static PuntoMes Punto(DatosCierreMensual d, DefinicionPunto def, int mes, DateTime inicio, DateTime fin)
    {
        PuntoMes Hecho(string? detalle = null) => new(def, EstadoPunto.Hecho, detalle ?? def.TextoHecho + ".");
        PuntoMes Falta(string detalle) => new(def, EstadoPunto.Falta, detalle);
        PuntoMes NoToca(string detalle) => new(def, EstadoPunto.NoToca, detalle);
        bool EnMes(DateTime f) => f.Date >= inicio && f.Date <= fin;
        PuntoMes Lista(IReadOnlyList<PendienteCierre> todos, string singular, string plural)
        {
            var del = todos.Where(x => EnMes(x.Fecha)).OrderBy(x => x.Fecha).ToList();
            if (del.Count == 0) return Hecho();
            var importe = del.Any(x => x.Importe is not null) ? $" por {Imp(del.Sum(x => x.Importe ?? 0m))}" : "";
            return Falta($"{Capital(N(del.Count, singular, plural))}{importe}: {Detalle(del.Select(x => x.Texto))}.");
        }

        switch (def.Punto)
        {
            case PuntoCierre.Extractos:
                return Extractos(d, mes, inicio, fin, Hecho, Falta, NoToca);
            case PuntoCierre.Movimientos:
                return Celda(d, "Bancos conciliados", mes, def, "No hay movimientos importados de este mes.");
            case PuntoCierre.Cuadre:
            {
                var cortes = Cortes(d.Bancos, d.Tramos, d.Ejercicio).Where(c => c.Fecha.Month == mes).ToList();
                if (cortes.Count == 0) return NoToca("No hay ningún extracto importado que acabe en este mes.");
                var mal = new List<string>();
                foreach (var c in cortes)
                {
                    if (!d.SaldosContables.TryGetValue((c.Banco.IdCuentaBancaria, c.Fecha), out var contable)) continue;
                    var dif = Math.Round(contable - c.SaldoExtracto, 2, MidpointRounding.AwayFromZero);
                    if (dif != 0)
                        mal.Add($"{c.Banco.Nombre} al {Fecha(c.Fecha)}: contabilidad {Imp(contable)}, extracto {Imp(c.SaldoExtracto)} (diferencia {Imp(dif)})");
                }
                return mal.Count == 0 ? Hecho($"{def.TextoHecho} ({N(cortes.Count, "banco", "bancos")}).") : Falta($"{string.Join("; ", mal)}. Busca en Líneas N43 los movimientos sin asiento o con otro importe.");
            }
            case PuntoCierre.Remesas:
            {
                if (!d.FechasRemesas.Any(EnMes)) return NoToca("No hay remesas en este mes.");
                return Lista(d.Remesas, "remesa sin terminar", "remesas sin terminar");
            }
            case PuntoCierre.Compras:
                return Lista(d.Compras, "factura de compra sin contabilizar", "facturas de compra sin contabilizar");
            case PuntoCierre.Recurrentes:
                return Lista(d.Recurrentes, "factura recurrente sin recibir", "facturas recurrentes sin recibir");
            case PuntoCierre.Programadas:
            {
                var sinEmitir = d.Programadas.Where(x => EnMes(x.Fecha)).OrderBy(x => x.Fecha).ToList();
                var sinEnviar = d.Correos.Where(x => EnMes(x.Fecha)).OrderBy(x => x.Fecha).ToList();
                if (sinEmitir.Count == 0 && sinEnviar.Count == 0) return Hecho();
                var partes = new List<string>();
                if (sinEmitir.Count > 0) partes.Add($"{Capital(N(sinEmitir.Count, "vencimiento sin emitir", "vencimientos sin emitir"))}: {Detalle(sinEmitir.Select(x => x.Texto))}");
                if (sinEnviar.Count > 0) partes.Add($"{Capital(N(sinEnviar.Count, "factura con el correo sin enviar", "facturas con el correo sin enviar"))}: {Detalle(sinEnviar.Select(x => x.Texto))}");
                return Falta(string.Join(". ", partes) + ".");
            }
            case PuntoCierre.Reservas:
            {
                if (!d.Reservas.TryGetValue(mes, out var v) || v.Total == 0) return Hecho();
                var partes = new List<string>();
                if (v.Pendientes > 0) partes.Add($"{N(v.Pendientes, "venta sin factura", "ventas sin factura")} ({Imp(v.ImportePendiente)})");
                if (v.EnBorrador > 0) partes.Add($"{N(v.EnBorrador, "con la factura en borrador", "con la factura en borrador")} ({Imp(v.ImporteEnBorrador)})");
                return Falta(Capital(string.Join(" y ", partes)) + ".");
            }
            case PuntoCierre.Comisiones:
                return Lista(d.Comisiones, "comisión sin compensar", "comisiones sin compensar");
            case PuntoCierre.Nominas:
                return Celda(d, "Nóminas", mes, def, "La sociedad no tiene nóminas importadas.");
            case PuntoCierre.Amortizacion:
                return Celda(d, "Amortizaciones", mes, def, "La sociedad no tiene activos amortizables ni asientos de amortización.");
            case PuntoCierre.Salud:
            {
                var graves = RevisionDiarioCuadra.Evaluar(1, d.Descuadrados.Where(x => EnMes(x.Fecha)).ToList(), d.Ejercicio).Elementos
                    .Concat(RevisionBancosCuadre.Evaluar(d.BancosSalud.Where(b => b.UltimoExtracto is DateTime f && EnMes(f)).ToList()).Elementos)
                    .Where(e => e.Gravedad == GravedadSalud.Grave).ToList();
                return graves.Count == 0 ? Hecho() : Falta($"{string.Join(". ", graves.Select(e => $"{e.Titulo}: {e.Explicacion.TrimEnd('.')}"))}.");
            }
            case PuntoCierre.Modelos:
                return Modelos(d, def, mes / 3);
            case PuntoCierre.Iva:
            {
                var p = Celda(d, "IVA liquidado", mes, def, "No hay nada que liquidar.");
                return p with { Destino = def.Destino with { Periodo = (mes / 3).ToString(CultureInfo.InvariantCulture) } };
            }
        }
        return NoToca("");
    }

    /// <summary>
    /// Un punto sacado de una fila de «Estado de los periodos» de Inicio: la celda del mes (o, en una fila trimestral, la del trimestre en su
    /// último mes). Sin la fila (la revisión no tiene nada que mirar), no toca.
    /// </summary>
    private static PuntoMes Celda(DatosCierreMensual d, string fila, int mes, DefinicionPunto def, string sinFila)
    {
        var f = d.Filas.FirstOrDefault(x => x.Nombre == fila);
        if (f is null) return new PuntoMes(def, EstadoPunto.NoToca, sinFila);
        CeldaPeriodo celda;
        if (f.Trimestral)
        {
            if (mes % 3 != 0) return new PuntoMes(def, EstadoPunto.NoToca, $"Es trimestral: toca en {RevisionPlazosIva.Mes(mes / 3 * 3 + 3)}.");
            celda = f.Celdas[mes / 3 - 1];
        }
        else celda = f.Celdas[mes - 1];
        var texto = Ayuda(celda.Ayuda);
        return celda.Estado switch
        {
            EstadoPeriodo.Hecho => new PuntoMes(def, EstadoPunto.Hecho, texto),
            EstadoPeriodo.NoToca => new PuntoMes(def, EstadoPunto.NoToca, texto),
            EstadoPeriodo.EnCurso => new PuntoMes(def, EstadoPunto.EnCurso, texto),
            _ => new PuntoMes(def, EstadoPunto.Falta, texto),
        };
    }

    /// <summary>El texto de la celda sin su prefijo («Bancos · noviembre: …»), con mayúscula inicial y punto final.</summary>
    internal static string Ayuda(string ayuda)
    {
        var i = ayuda.IndexOf(": ", StringComparison.Ordinal);
        var t = i >= 0 && i < 60 ? ayuda[(i + 2)..] : ayuda;
        t = Capital(t.Trim());
        return t.EndsWith('.') ? t : t + ".";
    }

    private static string Capital(string s) => MesCierre.Capital(s);

    private static string Detalle(IEnumerable<string> textos)
    {
        var lista = textos.ToList();
        return string.Join("; ", lista.Take(5)) + (lista.Count > 5 ? $" y {lista.Count - 5} más" : "");
    }

    /// <summary>Bancos que se miran: activos, no virtuales y con algún extracto desde el ejercicio anterior (una cuenta parada hace años no cuenta).</summary>
    public static IReadOnlyList<BancoCierre> BancosEnUso(IReadOnlyList<BancoCierre> bancos, IReadOnlyList<TramoExtractoN43> tramos, int ejercicio) =>
        bancos.Where(b => b.Activa && !b.Virtual && tramos.Any(t => t.IdCuentaBancaria == b.IdCuentaBancaria && t.Importado && t.Hasta.Year >= ejercicio - 1)).ToList();

    private static PuntoMes Extractos(DatosCierreMensual d, int mes, DateTime inicio, DateTime fin, Func<string?, PuntoMes> hecho, Func<string, PuntoMes> falta, Func<string, PuntoMes> noToca)
    {
        var bancos = BancosEnUso(d.Bancos, d.Tramos, d.Ejercicio);
        if (bancos.Count == 0) return noToca("No hay bancos con extractos N43 importados.");
        var faltan = new List<string>();
        var mirados = 0;
        foreach (var b in bancos)
        {
            var tramos = d.Tramos.Where(t => t.IdCuentaBancaria == b.IdCuentaBancaria && t.Importado).ToList();
            var cobertura = CarpetaBancosN43.Cobertura(tramos, b.IdCuentaBancaria, d.Ejercicio, d.Hoy)[mes - 1];
            if (cobertura == CoberturaMesN43.SinExtractos) continue;
            mirados++;
            if (cobertura == CoberturaMesN43.Falta)
            {
                var hasta = tramos.Where(t => t.Hasta <= fin).Select(t => (DateTime?)t.Hasta).Max();
                faltan.Add(hasta is DateTime h && h >= inicio ? $"{b.Nombre}: los extractos importados llegan hasta el {Fecha(h)}" : $"{b.Nombre}: faltan días del mes sin extracto");
            }
            foreach (var h in CarpetaBancosN43.Huecos(tramos, inicio, fin).Where(h => h.EntreImportados))
                faltan.Add($"{b.Nombre}: hueco del {Fecha(h.Desde)} al {Fecha(h.Hasta)} (el saldo no casa por {Imp(h.Diferencia)})");
        }
        if (mirados == 0) return noToca("Ningún banco tiene extractos de este mes ni anteriores.");
        return faltan.Count == 0 ? hecho(null)
            : falta($"{string.Join("; ", faltan)}. Descarga del banco el fichero Norma 43 de esos días e impórtalo en Bancos › Importar movimientos.");
    }

    /// <summary>
    /// Para cada banco en uso con cuenta contable y cada mes del ejercicio, el último día con extracto importado que acaba en ese mes y su saldo
    /// final: el punto «Bancos cuadrados» compara ese saldo con el contable a ese día.
    /// </summary>
    public static IReadOnlyList<(BancoCierre Banco, DateTime Fecha, decimal SaldoExtracto)> Cortes(IReadOnlyList<BancoCierre> bancos, IReadOnlyList<TramoExtractoN43> tramos, int ejercicio)
    {
        var r = new List<(BancoCierre, DateTime, decimal)>();
        foreach (var b in BancosEnUso(bancos, tramos, ejercicio).Where(b => b.Cuenta is { Length: > 0 }))
            foreach (var g in tramos.Where(t => t.IdCuentaBancaria == b.IdCuentaBancaria && t.Importado && t.Hasta.Year == ejercicio).GroupBy(t => t.Hasta.Month))
            {
                var ultimo = g.OrderBy(t => t.Hasta).ThenBy(t => t.Desde).Last();
                r.Add((b, ultimo.Hasta.Date, ultimo.SaldoFinal));
            }
        return r;
    }

    private static PuntoMes Modelos(DatosCierreMensual d, DefinicionPunto def, int trimestre)
    {
        var periodo = $"{trimestre}T";
        var modelos = ProConta.Contabilidad.Modelos.DefinicionModelo.Todos
            .Where(m => d.Modelos.Modelos.Contains(m.Id) && ProConta.Contabilidad.Modelos.PlazosModelos.Periodos(m.Id).Contains(periodo)).ToList();
        if (modelos.Count == 0) return new PuntoMes(def, EstadoPunto.NoToca, "La sociedad no tiene modelos trimestrales en «Modelos de la sociedad…».");
        var faltan = modelos.Where(m => d.Modelos.Presentada(m.Id, d.Ejercicio, periodo) is null).ToList();
        if (faltan.Count == 0)
            return new PuntoMes(def, EstadoPunto.Hecho, $"Presentados los del {periodo}: {string.Join(", ", modelos.Select(m => m.Id))}.", Destino: DestinoSalud.Modelos(modelos[0].Id, periodo));
        var lista = string.Join(", ", faltan.Select(m => $"{m.Id} (plazo hasta el {Fecha(ProConta.Contabilidad.Modelos.PlazosModelos.Plazo(m.Id, d.Ejercicio, periodo).Hasta)})"));
        return new PuntoMes(def, EstadoPunto.Falta,
            $"Sin presentar del {periodo}: {lista}. Si los presentó la gestoría, pulsa «Consultar a la AEAT» en Modelos tributarios.", Destino: DestinoSalud.Modelos(faltan[0].Id, periodo));
    }
}
