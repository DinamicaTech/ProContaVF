using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using ProConta.Contabilidad.Cuentas;
using ProConta.Datos.Persistencia;
using ProConta.Norma43.Asignacion;
using ProConta.Norma43.Importacion;
using ProConta.Norma43.Lineas;
using ProConta.Nucleo.Contexto;
using ProConta.Nucleo.Resultados;

namespace ProConta.Norma43.PayPal;

/// <summary>Cuenta bancaria «PayPal» de la sociedad y su 572.</summary>
public sealed record CuentaBancariaPayPal(int IdCuentaBancaria, int IdIdentidadContable, string CodigoCuenta, bool Creada);

/// <summary>Lo que hace (o haría) «Crear el extracto de PayPal…».</summary>
/// <param name="Pendientes">Movimientos de empresa que aún no entran: pendientes en PayPal o sin importe en euros, con el motivo.</param>
/// <param name="Socios">Líneas que compensan con la cuenta de socios la parte de los pagos de empresa pagada con saldo de PayPal.</param>
/// <param name="ImporteSocios">Neto de esas líneas: positivo, abonos (saldo de los socios que pagó la empresa).</param>
public sealed record ResumenExtractoPayPal(int Lineas, int Pagos, int Recargas, int Devoluciones, int Retiradas, decimal Cargos, decimal Abonos, int ConCuenta,
    IReadOnlyList<string> Pendientes, int? IdLote, string? CuentaContable, DateTime? Desde, DateTime? Hasta, int Socios = 0, decimal ImporteSocios = 0m, string? CuentaSocios = null)
{
    private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-ES");

    /// <summary>Hay algo que escribir: movimientos nuevos o líneas de compensación con la cuenta de socios.</summary>
    public bool HayCambios => Lineas > 0 || Socios > 0;

    private string TextoSocios => Socios == 0 ? "" :
        $" Parte pagada con saldo de PayPal: {Socios} {(Socios == 1 ? "línea" : "líneas")} contra la {CuentaSocios} de socios por {ImporteSocios.ToString("N2", Es)} €" +
        " (la 572 de PayPal queda a cero).";

    public string Texto => Lineas == 0
        ? (Socios > 0 ? $"{(IdLote is null ? "Se crearía" : "Creado")} un extracto de PayPal solo con la compensación.{TextoSocios}"
            : "No hay movimientos de empresa nuevos para el extracto de PayPal" + (Pendientes.Count > 0 ? $" ({Pendientes.Count} esperan: {Pendientes[0]})." : "."))
        : $"{(IdLote is null ? "Se crearía" : "Creado")} el extracto de PayPal del {Desde:dd/MM/yyyy} al {Hasta:dd/MM/yyyy}" + (CuentaContable is null ? "" : $" (cuenta {CuentaContable})") +
          $": {Lineas} líneas — {Pagos} pagos de empresa, {Recargas} recargas desde el banco o la tarjeta, {Devoluciones} devoluciones y {Retiradas} retiradas o abonos; " +
          $"cargos {Cargos.ToString("N2", Es)} €, abonos {Abonos.ToString("N2", Es)} €. {ConCuenta} {(IdLote is null ? "tendrían" : "tienen")} ya cuenta (traspasos del banco y palabras clave)" +
          (Pendientes.Count > 0 ? $"; {Pendientes.Count} esperan (pendientes en PayPal o sin importe en euros)." : ".") + TextoSocios;
}

/// <summary>
/// Línea que compensa con la cuenta de socios la parte de un pago de empresa pagada con saldo de PayPal (2026-12-05 12:06, opción A):
/// <paramref name="Importe"/> positivo es un abono en la 572 de PayPal (los socios pusieron el saldo); negativo, un cargo (lo devuelto que se
/// queda en el saldo vuelve a los socios).
/// </summary>
public sealed record CompensacionSaldoPayPal(string IdPago, DateTime Fecha, decimal Importe, string? Comercio);

/// <summary>
/// Extracto de la cuenta PayPal (norma43/integracion-con-paypal, entrega 2): PayPal es una cuenta bancaria más de la sociedad, con su 572
/// propia, y su extracto se crea desde los movimientos descargados que son de empresa (<see cref="ClasificadorPayPal"/>): el pago, la
/// recarga con que PayPal lo cubrió, sus devoluciones y la retirada al banco del dinero devuelto. Cada movimiento entra una sola vez (su
/// línea queda en MovimientosPayPal.IdLineaExtractoBancario): repetir crea un extracto solo con los nuevos. Las recargas desde el banco y las
/// retiradas al banco van a la cuenta puente de traspasos (5729999), donde se compensan con el cargo o el abono del banco; el resto toma la
/// cuenta de las palabras clave, como tras importar un Norma 43. No contabiliza nada.
/// </summary>
public sealed class ServicioExtractoPayPal(IBaseDatos bd, ICatalogoCuentas cuentas)
{
    public const string Formato = "PAYPAL";
    public const string VersionFormato = "API-REPORTING";
    public const string Entidad = "PYPL";
    public const string Oficina = "0000";
    public const string Cuenta = "0000000000";
    public const string NombreCuenta = "PayPal";
    public const string NombreSubcuenta = "PAYPAL";

    /// <summary>
    /// La cuenta bancaria PayPal de la sociedad con su 572; con <paramref name="crear"/>, si no existe la da de alta con la siguiente 572 libre
    /// del ejercicio («PAYPAL») y la apunta en la conexión. Si la 572 no está en el ejercicio, la trae con su código.
    /// </summary>
    public async Task<Resultado<CuentaBancariaPayPal?>> CuentaAsync(ContextoSociedadEjercicio contexto, bool crear)
    {
        var existente = await bd.EjecutarAsync(s => s.ConsultarPrimeroAsync(
            "SELECT cb.IdCuentaBancaria, cc.IdIdentidadContableBanco FROM CuentasBancarias AS cb LEFT JOIN ConfiguracionesContablesCuentaBancaria AS cc ON cb.IdCuentaBancaria = cc.IdCuentaBancaria " +
            "WHERE cb.IdSociedad = ? AND cb.EntidadOriginal = ? AND cb.Oficina = ? AND cb.Cuenta = ? AND cb.Divisa = 'EUR' ORDER BY cc.FechaDesde DESC",
            f => (Id: f.Entero("IdCuentaBancaria"), Identidad: f.EnteroNulo("IdIdentidadContableBanco")), contexto.IdSociedad, Entidad, Oficina, Cuenta));
        if (existente.Id > 0 && existente.Identidad is int identidad)
        {
            var codigo = await CodigoEnEjercicioAsync(contexto, identidad, crear);
            if (!codigo.EsCorrecto) return Resultado<CuentaBancariaPayPal?>.Fallo(codigo.Errores);
            if (crear)
            {
                var pendientes = await PendientesAsync(contexto, existente.Id, codigo.Valor);
                if (!pendientes.EsCorrecto) return Resultado<CuentaBancariaPayPal?>.Fallo(pendientes.Errores);
            }
            await ApuntarEnConexionAsync(contexto.IdSociedad, existente.Id);
            return Resultado<CuentaBancariaPayPal?>.Correcto(new CuentaBancariaPayPal(existente.Id, identidad, codigo.Valor, false));
        }
        if (!crear) return Resultado<CuentaBancariaPayPal?>.Correcto(null);
        var siguiente = await cuentas.SiguienteSubcuentaAsync(contexto, "572");
        if (siguiente is null)
            return Resultado<CuentaBancariaPayPal?>.Fallo(new Error("PayPal.Sin572Libre", $"No queda ninguna subcuenta 572 libre en el ejercicio {contexto.Ejercicio} para PayPal.", null,
                "La cuenta PayPal necesita su propia 572.", "Da de alta a mano una 572 «PAYPAL» en el Plan de cuentas y asóciala a la cuenta PayPal en Parámetros y tablas › Cobros y pagos › Cuentas bancarias (o con «Editar cuenta…» en Bancos)."));
        var alta = await cuentas.AltaSubcuentaAsync(contexto, siguiente, NombreSubcuenta);
        if (!alta.EsCorrecto) return Resultado<CuentaBancariaPayPal?>.Fallo(alta.Errores);
        var id = await bd.EnTransaccionAsync(async s =>
        {
            int idCuenta;
            if (existente.Id > 0) idCuenta = existente.Id;
            else
            {
                await s.EjecutarAsync("INSERT INTO CuentasBancarias (IdSociedad, IdEntidadFinanciera, EntidadOriginal, Oficina, Cuenta, Iban, Divisa, Nombre, Activa) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?)",
                    contexto.IdSociedad, null, Entidad, Oficina, Cuenta, null, "EUR", NombreCuenta, true);
                idCuenta = await s.UltimoIdAsync();
            }
            await s.EjecutarAsync("INSERT INTO ConfiguracionesContablesCuentaBancaria (IdCuentaBancaria, IdIdentidadContableBanco, IdIdentidadCuentaPuente, IdIdentidadSplit, IdIdentidadGastosDivisa, FechaDesde) " +
                "VALUES (?, ?, ?, ?, ?, ?)", idCuenta, alta.Valor.IdIdentidadContable, null, null, null, new DateTime(2000, 1, 1));
            return idCuenta;
        });
        var pend = await PendientesAsync(contexto, id, alta.Valor.Codigo);
        if (!pend.EsCorrecto) return Resultado<CuentaBancariaPayPal?>.Fallo(pend.Errores);
        await ApuntarEnConexionAsync(contexto.IdSociedad, id);
        return Resultado<CuentaBancariaPayPal?>.Correcto(new CuentaBancariaPayPal(id, alta.Valor.IdIdentidadContable, alta.Valor.Codigo, true));
    }

    public const string NombrePendientes = "PENDIENTES PAYPAL";

    /// <summary>
    /// La 555 de pendientes de la cuenta PayPal (<see cref="Conciliacion.CuentaPendientesN43"/>), como la de cualquier banco: donde va el pago de
    /// PayPal cuya línea de Santander estaba en la 555 de pendientes, y donde «Contabilizar pendientes» aparca las líneas sin cuenta. Si la
    /// configuración no la tiene, da de alta la 555 con el sufijo de la 572 de PayPal (5720002 → 5550002) o, si ese código está usado, la
    /// siguiente libre.
    /// </summary>
    private async Task<Resultado> PendientesAsync(ContextoSociedadEjercicio contexto, int idCuenta, string codigo572)
    {
        var tiene = await bd.EjecutarAsync(async s => await s.EscalarAsync(
            "SELECT COUNT(*) FROM ConfiguracionesContablesCuentaBancaria WHERE IdCuentaBancaria = ? AND IdIdentidadCuentaPuente IS NOT NULL", idCuenta));
        if (Convert.ToInt32(tiene, CultureInfo.InvariantCulture) > 0) return Resultado.Correcto();
        var propuesto = "555" + codigo572[3..];
        var usado = await bd.EjecutarAsync(async s => await s.EscalarAsync(
            "SELECT COUNT(*) FROM CuentasContables AS c INNER JOIN SociedadesEjercicios AS se ON c.IdSociedadEjercicio = se.IdSociedadEjercicio WHERE se.IdSociedad = ? AND c.Codigo = ?",
            contexto.IdSociedad, propuesto));
        var codigo = Convert.ToInt32(usado, CultureInfo.InvariantCulture) == 0 ? propuesto : await cuentas.SiguienteSubcuentaAsync(contexto, "555");
        if (codigo is null)
            return Resultado.Fallo(new Error("PayPal.Sin555Libre", $"No queda ninguna subcuenta 555 libre en el ejercicio {contexto.Ejercicio} para los pendientes de PayPal.", null,
                "La cuenta PayPal necesita su 555 de pendientes, como cualquier banco.", "Da de alta a mano una 555 «PENDIENTES PAYPAL» y ponla como cuenta puente de PayPal en Bancos."));
        var alta = await cuentas.AltaSubcuentaAsync(contexto, codigo, NombrePendientes);
        if (!alta.EsCorrecto) return Resultado.Fallo(alta.Errores);
        await bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE ConfiguracionesContablesCuentaBancaria SET IdIdentidadCuentaPuente = ? WHERE IdCuentaBancaria = ?",
            alta.Valor.IdIdentidadContable, idCuenta));
        return Resultado.Correcto();
    }

    private async Task<Resultado<string>> CodigoEnEjercicioAsync(ContextoSociedadEjercicio contexto, int identidad, bool traer)
    {
        var codigo = await bd.EjecutarAsync(async s => await s.EscalarAsync("SELECT TOP 1 Codigo FROM CuentasContables WHERE IdSociedadEjercicio = ? AND IdIdentidadContable = ?",
            contexto.IdSociedadEjercicio, identidad) as string);
        if (codigo is not null) return Resultado<string>.Correcto(codigo.Trim());
        var ultimo = await bd.EjecutarAsync(async s => await s.EscalarAsync("SELECT TOP 1 Codigo FROM CuentasContables WHERE IdIdentidadContable = ? ORDER BY IdSociedadEjercicio DESC", identidad) as string);
        if (!traer || ultimo is null)
            return Resultado<string>.Fallo(new Error("PayPal.572NoEnEjercicio", $"La 572 de PayPal no está en el ejercicio {contexto.Ejercicio}.", null, null,
                "Tráela al ejercicio desde el Plan de cuentas y vuelve a intentarlo."));
        var traida = await cuentas.AltaOTraerSubcuentaAsync(contexto, ultimo.Trim(), NombreSubcuenta);
        return traida.EsCorrecto ? Resultado<string>.Correcto(traida.Valor.Codigo) : Resultado<string>.Fallo(traida.Errores);
    }

    private Task ApuntarEnConexionAsync(string idSociedad, int idCuenta) => bd.EjecutarAsync(s =>
        s.EjecutarAsync($"UPDATE {ServicioPayPal.TablaConexiones} SET IdCuentaBancaria = ? WHERE IdSociedad = ? AND (IdCuentaBancaria IS NULL OR IdCuentaBancaria <> ?)", idCuenta, idSociedad, idCuenta));

    /// <summary>Simula «Crear el extracto de PayPal…» sin escribir nada.</summary>
    public async Task<ResumenExtractoPayPal> SimularAsync(string idSociedad)
    {
        var desde = await DesdeAsync(idSociedad);
        var (nuevas, pendientes, socios, cuentaSocios) = await bd.EjecutarAsync(async s =>
        {
            var todos = await ServicioPayPal.LeerAsync(s, idSociedad);
            var (n, p) = Seleccionar(todos, desde);
            return (n, p, Compensaciones(todos, n, await CompensadoAsync(s, idSociedad)), await CuentaSociosAsync(s, idSociedad));
        });
        var traspasos = nuevas.Count(m => EsTraspasoBanco(m));
        return Resumen(nuevas, pendientes, traspasos, null, null, socios, cuentaSocios);
    }

    /// <summary>Subcuenta de socios por defecto para la parte pagada con saldo de PayPal (2026-12-05 12:06).</summary>
    public const string CuentaSociosPorDefecto = "5510001";

    /// <summary>Principio del concepto de las líneas de compensación con la cuenta de socios; acaban en «pago &lt;id del pago&gt;».</summary>
    public const string ConceptoSocios = "PAYPAL Pagado con saldo de los socios";

    /// <summary>
    /// Compensación de la parte pagada con saldo de PayPal (2026-12-05 12:06, opción A: contra la cuenta de socios, 5510001). En la 572 de
    /// PayPal, cada pago de empresa con lo que cuelga de él (recargas, devoluciones, retiradas) debería sumar cero: lo que PayPal sacó del banco
    /// es lo que pagó, y lo devuelto se retira al banco. Si no suma cero, la diferencia es saldo de PayPal, que es de los socios: el pago lo cubrió
    /// en parte con saldo (abono contra la cuenta de socios), o lo devuelto se quedó en el saldo (cargo). Solo con todo el grupo en el extracto
    /// (si algo espera, se compensa cuando entre) y descontando lo ya compensado, así que repetir no duplica nada.
    /// </summary>
    internal static IReadOnlyList<CompensacionSaldoPayPal> Compensaciones(IReadOnlyList<MovimientoPayPal> todos, IReadOnlyCollection<MovimientoPayPal> nuevas,
        IReadOnlyDictionary<string, decimal> compensado)
    {
        var clases = ClasificadorPayPal.Clasificar(todos);
        var entran = nuevas.Select(m => m.IdTransaccion).ToHashSet(StringComparer.Ordinal);
        var r = new List<CompensacionSaldoPayPal>();
        var grupos = todos.Where(m => clases.TryGetValue(m.IdTransaccion, out var c) && c.Clase == ClasePayPal.Empresa && c.VaAlExtracto)
            .GroupBy(m => clases[m.IdTransaccion].IdPago ?? m.IdTransaccion, StringComparer.Ordinal);
        foreach (var g in grupos)
        {
            if (g.Any(m => m.IdLineaExtracto is null && !entran.Contains(m.IdTransaccion))) continue;
            var neto = g.Sum(m => Sentido(m) == "H" ? ImporteLinea(m) : -ImporteLinea(m)) + compensado.GetValueOrDefault(g.Key);
            if (neto == 0m) continue;
            var pago = g.FirstOrDefault(m => m.IdTransaccion == g.Key) ?? g.First();
            r.Add(new CompensacionSaldoPayPal(g.Key, g.Max(m => m.Fecha).Date, -neto, pago.NombreContraparte));
        }
        return r.OrderBy(c => c.Fecha).ThenBy(c => c.IdPago, StringComparer.Ordinal).ToList();
    }

    /// <summary>Concepto de la línea de compensación de un pago.</summary>
    internal static string ConceptoCompensacion(CompensacionSaldoPayPal c) =>
        string.Join(" · ", new[] { ConceptoSocios, c.Comercio?.Trim(), "pago " + c.IdPago }.Where(p => !string.IsNullOrWhiteSpace(p)));

    /// <summary>Lo ya compensado con la cuenta de socios por pago (abonos en positivo), leído de las líneas de compensación del extracto de PayPal.</summary>
    private static async Task<IReadOnlyDictionary<string, decimal>> CompensadoAsync(ISesionDatos s, string idSociedad)
    {
        var lineas = await s.ConsultarAsync(
            "SELECT l.Sentido, l.Importe, l.ConceptoCompleto FROM (LineasExtractoBancario AS l INNER JOIN ExtractosBancarios AS e ON l.IdExtractoBancario = e.IdExtractoBancario) " +
            "INNER JOIN LotesImportacionBancaria AS lo ON e.IdLoteImportacionBancaria = lo.IdLoteImportacionBancaria " +
            "WHERE lo.IdSociedad = ? AND lo.Formato = ? AND lo.Estado <> ? AND l.ConceptoCompleto LIKE ?",
            f => (Sentido: (f.Texto("Sentido") ?? "").Trim(), Importe: f.Decimal("Importe"), Concepto: f.Texto("ConceptoCompleto") ?? ""),
            idSociedad, Formato, ServicioImportacionN43.EstadoRevertido, ConceptoSocios + "%");
        return CompensadoDe(lineas);
    }

    /// <summary>Lo ya compensado por pago a partir de las líneas de compensación (sentido, importe y concepto «… · pago &lt;id&gt;»).</summary>
    internal static IReadOnlyDictionary<string, decimal> CompensadoDe(IEnumerable<(string Sentido, decimal Importe, string Concepto)> lineas)
    {
        var r = new Dictionary<string, decimal>(StringComparer.Ordinal);
        foreach (var l in lineas)
        {
            var i = l.Concepto.LastIndexOf(" · pago ", StringComparison.Ordinal);
            if (i < 0) continue;
            var pago = l.Concepto[(i + 8)..].Trim();
            r[pago] = r.GetValueOrDefault(pago) + (l.Sentido == "H" ? l.Importe : -l.Importe);
        }
        return r;
    }

    /// <summary>La subcuenta de socios de la conexión («PayPal · Conexión»), o la 5510001 si no tiene.</summary>
    internal static async Task<string> CuentaSociosAsync(ISesionDatos s, string idSociedad) =>
        await s.EscalarAsync($"SELECT CuentaSocios FROM {ServicioPayPal.TablaConexiones} WHERE IdSociedad = ?", idSociedad) is string c && !string.IsNullOrWhiteSpace(c)
            ? c.Trim() : CuentaSociosPorDefecto;

    /// <summary>
    /// Crea el extracto con los movimientos de empresa que aún no tienen línea (desde la fecha de la conexión): un lote PAYPAL con un extracto
    /// de la cuenta bancaria PayPal (que se da de alta si no existe), una línea por movimiento, y las cuentas de traspaso y de palabras clave.
    /// </summary>
    public async Task<Resultado<ResumenExtractoPayPal>> CrearAsync(ContextoSociedadEjercicio contexto, CancellationToken cancelacion = default)
    {
        var desde = await DesdeAsync(contexto.IdSociedad);
        var (nuevas, pendientes, socios, cuentaSocios) = await bd.EjecutarAsync(async s =>
        {
            var todos = await ServicioPayPal.LeerAsync(s, contexto.IdSociedad);
            var (n, p) = Seleccionar(todos, desde);
            return (n, p, Compensaciones(todos, n, await CompensadoAsync(s, contexto.IdSociedad)), await CuentaSociosAsync(s, contexto.IdSociedad));
        });
        if (nuevas.Count == 0 && socios.Count == 0) return Resultado<ResumenExtractoPayPal>.Correcto(Resumen(nuevas, pendientes, 0, null, null, socios, cuentaSocios));
        var cuenta = await CuentaAsync(contexto, crear: true);
        if (!cuenta.EsCorrecto) return Resultado<ResumenExtractoPayPal>.Fallo(cuenta.Errores);
        var cb = cuenta.Valor!;
        return await bd.EnTransaccionAsync(async s =>
        {
            // Una línea por movimiento y, al final de su día, la compensación con la cuenta de socios de cada pago que la necesita.
            var lineas = nuevas.Select(m => new LineaPayPal(m.Fecha.Date, m.Importe < 0 ? 1 : 0, m.IdTransaccion, Sentido(m), ImporteLinea(m), Concepto(m), m, null))
                .Concat(socios.Select(c => new LineaPayPal(c.Fecha, 2, c.IdPago, c.Importe > 0 ? "H" : "D", Math.Abs(c.Importe), ConceptoCompensacion(c), null, c)))
                .OrderBy(l => l.Fecha).ThenBy(l => l.Orden).ThenBy(l => l.Clave, StringComparer.Ordinal).ToList();
            var totalCargos = lineas.Where(l => l.Sentido == "D").Sum(l => l.Importe);
            var totalAbonos = lineas.Where(l => l.Sentido == "H").Sum(l => l.Importe);
            var numCargos = lineas.Count(l => l.Sentido == "D");
            var numAbonos = lineas.Count - numCargos;
            var inicial = await s.ConsultarPrimeroAsync(
                "SELECT TOP 1 e.SaldoFinal FROM ExtractosBancarios AS e INNER JOIN LotesImportacionBancaria AS lo ON e.IdLoteImportacionBancaria = lo.IdLoteImportacionBancaria " +
                "WHERE e.IdCuentaBancaria = ? AND lo.Estado <> ? ORDER BY e.FechaFin DESC, e.IdExtractoBancario DESC",
                f => (decimal?)f.Decimal("SaldoFinal"), cb.IdCuentaBancaria, ServicioImportacionN43.EstadoRevertido) ?? 0m;
            var final = inicial + totalAbonos - totalCargos;
            var d = lineas[0].Fecha;
            var h = lineas[^1].Fecha;
            var ids = string.Join("\n", lineas.Select(l => (l.Compensacion is null ? "" : "socios:") + l.Clave + (l.Compensacion is null ? "" : ":" + l.Compensacion.Importe.ToString(CultureInfo.InvariantCulture))));
            var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(ids)));
            var ahora = DateTime.Now;
            ahora = ahora.AddTicks(-(ahora.Ticks % TimeSpan.TicksPerSecond));
            await s.EjecutarAsync(
                "INSERT INTO LotesImportacionBancaria (IdSociedad, Formato, VersionEsquema, NombreFichero, RutaOrigen, HashSha256Contenido, TamanoBytes, Codificacion, Estado, " +
                "FechaHoraInicio, FechaHoraFin, NumeroRegistrosDeclarado, NumeroRegistrosLeido, NumeroExtractos, NumeroMovimientos, NumeroErrores, NumeroAdvertencias) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
                contexto.IdSociedad, Formato, VersionFormato, $"PayPal (API) {d:dd-MM-yyyy} a {h:dd-MM-yyyy}", null, hash, 0, "N/A", ServicioImportacionN43.EstadoImportado,
                ahora, ahora, lineas.Count, lineas.Count, 1, lineas.Count, 0, 0);
            var idLote = await s.UltimoIdAsync();
            await s.EjecutarAsync(
                "INSERT INTO ExtractosBancarios (IdLoteImportacionBancaria, OrdinalExtracto, IdCuentaBancaria, Entidad, Oficina, Cuenta, Divisa, FechaInicio, FechaFin, SentidoSaldoInicial, " +
                "SaldoInicial, Modalidad, Nombre, NumeroApuntesDebeDeclarado, TotalDebeDeclarado, NumeroApuntesHaberDeclarado, TotalHaberDeclarado, NumeroApuntesDebeCalculado, " +
                "TotalDebeCalculado, NumeroApuntesHaberCalculado, TotalHaberCalculado, CodigoSeguridad, SaldoFinal, EstadoCuadre, TextoCabeceraOriginal, TextoCierreOriginal) " +
                "VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
                idLote, 1, cb.IdCuentaBancaria, Entidad, Oficina, Cuenta, "EUR", d, h, inicial < 0 ? "D" : "H", Math.Abs(inicial), null, NombreCuenta,
                numCargos, totalCargos, numAbonos, totalAbonos, numCargos, totalCargos, numAbonos, totalAbonos, null, final, "CUADRADO",
                Recortar($"PayPal · movimientos de empresa del {d:dd/MM/yyyy} al {h:dd/MM/yyyy}", 80),
                Recortar($"{numCargos} cargos {totalCargos.ToString("0.00", CultureInfo.InvariantCulture)} · {numAbonos} abonos {totalAbonos.ToString("0.00", CultureInfo.InvariantCulture)}", 80));
            var idExtracto = await s.UltimoIdAsync();
            var conCuenta = 0;
            var puentes = new Dictionary<int, int?>();
            var cuentasSocios = new Dictionary<int, int?>();
            var orden = 0;
            foreach (var l in lineas)
            {
                cancelacion.ThrowIfCancellationRequested();
                orden++;
                await s.EjecutarAsync(
                    "INSERT INTO LineasExtractoBancario (IdExtractoBancario, OrdinalMovimiento, NumeroLineaFisica, OficinaOrigen, FechaOperacion, FechaValor, ConceptoComun, ConceptoPropio, " +
                    "Sentido, Importe, Documento, Referencia1, Referencia2, ConceptoCompleto, EntidadOficinaDestino, TextoOriginal) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
                    idExtracto, orden, orden, null, l.Fecha, l.Fecha, "99", null, l.Sentido, l.Importe, null, null, null, l.Concepto, null, Recortar(l.Concepto, 80));
                var idLinea = await s.UltimoIdAsync();
                int? identidad;
                string origen;
                if (l.Mov is { } m)
                {
                    await s.EjecutarAsync($"UPDATE {ServicioPayPal.TablaMovimientos} SET IdLineaExtractoBancario = ? WHERE IdSociedad = ? AND IdTransaccion = ?", idLinea, contexto.IdSociedad, m.IdTransaccion);
                    if (!EsTraspasoBanco(m)) continue;
                    // Recarga desde el banco o retirada al banco: traspaso entre bancos propios, a la cuenta puente del ejercicio del movimiento.
                    if (!puentes.TryGetValue(l.Fecha.Year, out identidad))
                        puentes[l.Fecha.Year] = identidad = await CuentaDelEjercicioAsync(s, contexto.IdSociedad, l.Fecha.Year, ServicioLineasN43.CuentaPuentePredeterminada);
                    origen = ServicioLineasN43.OrigenTraspaso;
                }
                else
                {
                    // Parte pagada con saldo de PayPal: contra la cuenta de socios del ejercicio de la línea.
                    if (!cuentasSocios.TryGetValue(l.Fecha.Year, out identidad))
                        cuentasSocios[l.Fecha.Year] = identidad = await CuentaDelEjercicioAsync(s, contexto.IdSociedad, l.Fecha.Year, cuentaSocios);
                    if (identidad is null)
                        pendientes = [.. pendientes, $"Compensación del pago {l.Clave} del {l.Fecha:dd/MM/yyyy}: falta la {cuentaSocios} en el ejercicio {l.Fecha.Year}; la línea queda sin cuenta"];
                    origen = ServicioReasignacionPayPal.OrigenPayPal;
                }
                if (identidad is not int idCuenta) continue;
                await s.EjecutarAsync(
                    "INSERT INTO ImputacionesLineaExtractoBancario (IdLineaExtractoBancario, IdIdentidadContable, Rol, ImporteFirmado, Origen, Confianza, Estado, Concepto, IdCentroCoste, IdPalabraClaveBancaria) " +
                    "VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
                    idLinea, idCuenta, AsignadorCuentasN43.Rol, l.Sentido == "D" ? l.Importe : -l.Importe, origen, null, AsignadorCuentasN43.Estado, l.Concepto, null, null);
                if (l.Mov is not null) conCuenta++;
            }
            var asignacion = await AsignadorCuentasN43.AsignarAsync(s, contexto.IdSociedad, idLote, escribir: true, incluirAsignadas: false, cancelacion);
            return Resultado<ResumenExtractoPayPal>.Correcto(Resumen(nuevas, pendientes, conCuenta + asignacion.Asignadas,
                idLote, cb.CodigoCuenta, socios, cuentaSocios));
        }, cancelacion);
    }

    /// <summary>Línea del extracto que se va a crear: de un movimiento o de una compensación con la cuenta de socios.</summary>
    private sealed record LineaPayPal(DateTime Fecha, int Orden, string Clave, string Sentido, decimal Importe, string Concepto, MovimientoPayPal? Mov, CompensacionSaldoPayPal? Compensacion);

    private static ResumenExtractoPayPal Resumen(IReadOnlyList<MovimientoPayPal> nuevas, IReadOnlyList<string> pendientes, int conCuenta, int? idLote, string? cuenta,
        IReadOnlyList<CompensacionSaldoPayPal> socios, string cuentaSocios)
    {
        var fechas = nuevas.Select(m => m.Fecha.Date).Concat(socios.Select(c => c.Fecha)).ToList();
        return new(nuevas.Count, nuevas.Count(ClasificadorPayPal.EsPagoSaliente), nuevas.Count(m => EventosPayPal.EsRecarga(m.Evento)),
            nuevas.Count(m => (m.Evento ?? "").StartsWith("T11", StringComparison.OrdinalIgnoreCase) || m.Evento == "T0805"),
            nuevas.Count(m => m.Evento is "T0400" or "T0403" or "T0600"),
            nuevas.Where(m => Sentido(m) == "D").Sum(ImporteLinea), nuevas.Where(m => Sentido(m) == "H").Sum(ImporteLinea), conCuenta, pendientes, idLote, cuenta,
            fechas.Count == 0 ? null : fechas.Min(), fechas.Count == 0 ? null : fechas.Max(), socios.Count, socios.Sum(c => c.Importe), cuentaSocios);
    }

    /// <summary>Movimientos que entran en el extracto (de empresa, completados, con importe en euros y sin línea) y los que esperan, con su motivo.</summary>
    internal static (IReadOnlyList<MovimientoPayPal> Nuevas, IReadOnlyList<string> Pendientes) Seleccionar(IReadOnlyList<MovimientoPayPal> todos, DateTime desde)
    {
        var clases = ClasificadorPayPal.Clasificar(todos);
        var nuevas = new List<MovimientoPayPal>();
        var pendientes = new List<string>();
        foreach (var m in todos)
        {
            if (!clases.TryGetValue(m.IdTransaccion, out var c) || !c.VaAlExtracto || m.IdLineaExtracto is not null || m.Fecha.Date < desde.Date) continue;
            if (m.Estado != "S") { pendientes.Add($"{EventosPayPal.Nombre(m.Evento)} del {m.Fecha:dd/MM/yyyy}: pendiente en PayPal"); continue; }
            if (ImporteEur(m) is null) { pendientes.Add($"{EventosPayPal.Nombre(m.Evento)} del {m.Fecha:dd/MM/yyyy} en {m.Moneda}: PayPal no dio el importe en euros"); continue; }
            nuevas.Add(m);
        }
        return (nuevas, pendientes);
    }

    /// <summary>Recarga desde la cuenta bancaria o retirada a ella: su contrapartida es el movimiento del banco (traspaso).</summary>
    public static bool EsTraspasoBanco(MovimientoPayPal m) => m.Evento is "T0300" or "T0400" or "T0403";

    internal static decimal? ImporteEur(MovimientoPayPal m) => m.ImporteEur ?? (string.Equals(m.Moneda, "EUR", StringComparison.OrdinalIgnoreCase) ? m.Importe : null);
    internal static decimal ImporteLinea(MovimientoPayPal m) => Math.Abs(ImporteEur(m) ?? 0m);

    /// <summary>D (cargo: sale dinero de PayPal) o H (abono: entra).</summary>
    internal static string Sentido(MovimientoPayPal m) => (ImporteEur(m) ?? m.Importe) < 0 ? "D" : "H";

    /// <summary>Concepto de la línea: tipo de movimiento, comercio, correo, artículo, moneda original e identificador de PayPal.</summary>
    internal static string Concepto(MovimientoPayPal m)
    {
        var partes = new List<string> { "PAYPAL " + EventosPayPal.Nombre(m.Evento) };
        if (!string.IsNullOrWhiteSpace(m.NombreContraparte)) partes.Add(m.NombreContraparte.Trim());
        if (!string.IsNullOrWhiteSpace(m.CorreoContraparte)) partes.Add(m.CorreoContraparte.Trim());
        if (!string.IsNullOrWhiteSpace(m.Articulo)) partes.Add(Recortar(m.Articulo.Trim(), 120));
        if (!string.Equals(m.Moneda, "EUR", StringComparison.OrdinalIgnoreCase))
            partes.Add($"{Math.Abs(m.Importe).ToString("0.00", CultureInfo.InvariantCulture)} {m.Moneda}");
        if (!string.IsNullOrWhiteSpace(m.ReferenciaBanco)) partes.Add("ref. banco " + m.ReferenciaBanco.Trim());
        partes.Add("id " + m.IdTransaccion);
        return string.Join(" · ", partes);
    }

    private Task<DateTime> DesdeAsync(string idSociedad) => bd.EjecutarAsync(async s =>
        await s.EscalarAsync($"SELECT DescargarDesde FROM {ServicioPayPal.TablaConexiones} WHERE IdSociedad = ?", idSociedad) is DateTime d ? d : ServicioPayPal.DesdePorDefecto);

    private static async Task<int?> CuentaDelEjercicioAsync(ISesionDatos s, string idSociedad, int anio, string codigo)
    {
        var id = await s.EscalarAsync(
            "SELECT TOP 1 c.IdIdentidadContable FROM CuentasContables AS c INNER JOIN SociedadesEjercicios AS se ON c.IdSociedadEjercicio = se.IdSociedadEjercicio " +
            "WHERE se.IdSociedad = ? AND se.Ejercicio = ? AND c.Codigo = ?", idSociedad, anio.ToString(CultureInfo.InvariantCulture), codigo);
        return id is null or DBNull ? null : Convert.ToInt32(id, CultureInfo.InvariantCulture);
    }

    private static string Recortar(string t, int largo) => t.Length <= largo ? t : t[..largo];
}

/// <summary>Servicios contables de PayPal (entrega 2) que Bancos ofrece desde la vista previa.</summary>
/// <param name="Cuadre">«Comprobar el cuadre con el banco…» (2026-12-06 09:05); sin él no se ofrece.</param>
public sealed record ServiciosContablesPayPal(ServicioExtractoPayPal Extracto, ServicioReasignacionPayPal Reasignacion, PagosConSaldoPayPal ConSaldo, ServicioCuadrePayPal? Cuadre = null);
