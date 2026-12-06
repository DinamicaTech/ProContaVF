using System.Globalization;
using System.IO;
using ProConta.Contabilidad.Cuentas;
using ProConta.Datos.Esquema.Migraciones;
using ProConta.Datos.Persistencia;
using ProConta.Mantenimiento;
using ProConta.Norma43.Conciliacion;
using ProConta.Norma43.Importacion;
using ProConta.Norma43.Lineas;
using ProConta.Norma43.PayPal;
using ProConta.Norma43.UI.VistaModelos;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;
using ProConta.Pruebas.Access;
using ProConta.UI.Base.Controles;

namespace ProConta.Norma43.Tests;

/// <summary>
/// Integración con PayPal, entrega 2 (norma43/integracion-con-paypal) contra una copia de pruebas con datos inventados: marcar pagos, crear el
/// extracto de PayPal (idempotente), cruzar y reasignar las líneas de PayPal del banco a traspaso, con los invariantes contables: el diario
/// cuadra, la 572 de PayPal y la cuenta puente quedan a cero, el banco no deja nada de PayPal en su 555 y su saldo no cambia.
/// </summary>
[Trait("Categoria", "Access")]
[Trait("Area", "Norma43")]
public sealed class PayPalContabilidadAccessTests : IDisposable
{
    private readonly BdPruebas _copia = BdPruebas.Nueva();
    private readonly ContextoSociedadEjercicio _ctx = new("T01", 9001, 2026);
    private readonly Actor _actor = new("Pruebas");
    private readonly Dictionary<string, int> _identidades = [];

    public void Dispose() => _copia.Dispose();

    private IBaseDatos Bd => _copia.Bd();
    private ServicioPayPal PayPal => new(Bd, new PayPalTests.ClienteFalso(), () => new DateTime(2026, 2, 20, 9, 0, 0, DateTimeKind.Utc));
    private ServicioExtractoPayPal Extracto => new(Bd, new CatalogoCuentasAccess(Bd));
    private ServicioReasignacionPayPal Reasignacion => new(Bd, new ServicioConciliacionN43(Bd));

    private static string T(string id, string dia, string evento, string importe, string? referencia = null, string? banco = null) =>
        PayPalTests.Transaccion(id, $"2026-02-{dia}T10:00:00+0000", evento, importe, "EUR", referencia, banco);

    private static Mov M(int dia, decimal importe, bool cargo, string concepto) => new(new DateTime(2026, 2, dia), importe, cargo, concepto, Comun: "99");

    /// <summary>
    /// Sociedad T01 con 2026, Santander ficticio (5720001 y su 555, 5550015) con cuatro movimientos de PayPal: L1 con su referencia y la 410 del
    /// comercio, L2 sin referencia (texto cortado) aparcado en la 555, L3 con referencia y un gasto, y L4, el abono de una retirada de PayPal, sin
    /// cuenta. En PayPal: tres pagos de empresa (uno devuelto y retirado al banco), uno con tarjeta y otro con saldo. Devuelve los Id de L1-L4.
    /// </summary>
    private async Task<int[]> PrepararAsync()
    {
        await DatosSinteticos.SociedadAsync(Bd, "T01", "Sociedad sintética");
        await DatosSinteticos.EjercicioAsync(Bd, 9001, "T01", 2026);
        var catalogo = new CatalogoCuentasAccess(Bd);
        foreach (var (codigo, nombre) in new[]
                 {
                     ("5720001", "Banco ficticio"), ("5550015", "Pendientes banco ficticio"), ("4100001", "Acreedor ficticio"), ("6290001", "Servicios ficticios"),
                     (ServicioLineasN43.CuentaPuentePredeterminada, "Traspasos entre bancos"),
                 })
        {
            var c = await catalogo.AltaAsync(_ctx, new AltaCuenta(codigo, nombre));
            Assert.True(c.EsCorrecto, c.Error?.ToString());
            _identidades[codigo] = c.Valor.IdIdentidadContable;
        }
        await Bd.EjecutarAsync(async s =>
        {
            await s.EjecutarAsync("INSERT INTO CuentasBancarias (IdSociedad, EntidadOriginal, Oficina, Cuenta, Divisa, Nombre, Activa) VALUES (?, ?, ?, ?, ?, ?, ?)",
                "T01", "0049", "1500", "0012345678", "EUR", "Banco ficticio", true);
            var id = await s.UltimoIdAsync();
            return await s.EjecutarAsync("INSERT INTO ConfiguracionesContablesCuentaBancaria (IdCuentaBancaria, IdIdentidadContableBanco, IdIdentidadCuentaPuente, FechaDesde) VALUES (?, ?, ?, ?)",
                id, _identidades["5720001"], _identidades["5550015"], new DateTime(2000, 1, 1));
        });
        async Task PalabraPayPalAsync() => await Bd.EjecutarAsync(async s =>
        {
            // Palabra clave antigua con «PayPal» (se crea tras importar, para no asignar la cuenta en la importación): se desactiva, no se borra.
            return await s.EjecutarAsync("INSERT INTO PalabrasClaveBancarias (IdSociedad, Entidad, Sentido, PalabraClave, PalabraClave2, IdIdentidadContable, Especial, Activa) VALUES (?, ?, ?, ?, ?, ?, ?, ?)",
                "T01", null, "H", "PAYPAL", null, _identidades["6290001"], null, true);
        });
        Mov[] movs =
        [
            M(2, 24.19m, true, "RECIBO PAYPAL EUROPE 5VE22254269KL 1000000000001/PAYPAL"),
            M(4, 30.00m, true, "RECIBO PAYPAL EUROPE 5VE22254269KL 1000000000005/PAYPAL"),
            M(9, 50.00m, true, "RECIBO PayPal Europe MANDATO 5VE22254269KL, DE"),
            M(12, 30.00m, false, "PPLXLU02.PAYPAL YYW0000000000005"),
        ];
        var bytes = new FicheroSintetico().Cuenta("0049", "1500", "0012345678", movs.Min(m => m.Fecha), movs.Max(m => m.Fecha), 1000m, "EMPRESA FICTICIA", movs).Bytes();
        Assert.Equal(VeredictoImportacion.Importable, (await new ServicioImportacionN43(Bd).ImportarAsync(_ctx, bytes, "banco.n43", null, _actor)).Veredicto);
        var ids = (await Bd.EjecutarAsync(s => s.ConsultarAsync("SELECT IdLineaExtractoBancario FROM LineasExtractoBancario ORDER BY FechaOperacion",
            f => f.Entero("IdLineaExtractoBancario")))).ToArray();
        int L1 = ids[0], L3 = ids[1], L2 = ids[2];
        // Estado de partida: L1 con la 410 del comercio, L3 con un gasto, L2 aparcada en la 555; todas contabilizadas.
        var lineas = new ServicioLineasN43(Bd);
        Assert.Empty((await lineas.AsignarCuentaAsync("T01", [L1], _identidades["4100001"], _actor)).Rechazadas);
        Assert.Empty((await lineas.AsignarCuentaAsync("T01", [L3], _identidades["6290001"], _actor)).Rechazadas);
        Assert.Empty((await lineas.AparcarEnPendientesAsync("T01", [L2], _actor)).Rechazadas);
        var cont = await new ServicioConciliacionN43(Bd).ContabilizarLineasAsync("T01", [L1, L2, L3], _actor);
        Assert.True(cont.Rechazadas.Count == 0, string.Join(" | ", cont.Rechazadas.SelectMany(x => x.Value).Select(e => e.ToString())));
        await PalabraPayPalAsync();

        // Conexión de PayPal y sus movimientos (inventados).
        var conexion = new ProveedorConexionPayPal(Bd, PayPal);
        var c0 = new ContextoMantenimiento(_ctx, "Sociedad sintética", _actor);
        var r = Assert.Single(await conexion.ListarAsync(c0));
        r["ClienteId"] = "CLIENTE-FICTICIO";
        r["Secreto"] = "secreto-ficticio";
        Assert.True((await conexion.GuardarAsync(r, c0)).EsCorrecto);
        await PayPal.GuardarAsync("T01", LectorTransaccionesPayPal.LeerPagina(PayPalTests.Pagina(1,
            T("P1", "01", "T0003", "-24.19"), T("R1", "01", "T0300", "24.19", "P1", "1000000000001"),
            T("P2", "05", "T0006", "-50.00"), T("R2", "05", "T0300", "50.00", "P2", "1000000000002"),
            T("P5", "03", "T0003", "-30.00"), T("R5", "03", "T0300", "30.00", "P5", "1000000000005"),
            T("D5", "08", "T1107", "30.00", "P5"), T("W5", "10", "T0403", "-30.00", "P5", "YYW0000000000005"),
            T("P3", "06", "T0003", "-10.00"), T("K3", "06", "T0700", "10.00", "P3"),
            T("P4", "07", "T0003", "-7.50"))).Movimientos);
        return ids;
    }

    private Task<decimal> SaldoAsync(string cuenta) => Bd.EjecutarAsync(async s =>
        await s.EscalarAsync("SELECT SUM(IIF(ImporteDebe IS NULL, 0, ImporteDebe)) - SUM(IIF(ImporteHaber IS NULL, 0, ImporteHaber)) FROM Apuntes WHERE CuentaContable = ?", cuenta) is { } v and not DBNull
            ? Convert.ToDecimal(v, CultureInfo.InvariantCulture) : 0m);

    private Task<decimal> DescuadreAsync() => Bd.EjecutarAsync(async s =>
        Convert.ToDecimal(await s.EscalarAsync("SELECT SUM(IIF(ImporteDebe IS NULL, 0, ImporteDebe)) - SUM(IIF(ImporteHaber IS NULL, 0, ImporteHaber)) FROM Apuntes"), CultureInfo.InvariantCulture));

    private async Task<Dictionary<string, MovimientoPayPal>> MovimientosAsync() => (await PayPal.MovimientosAsync("T01")).ToDictionary(m => m.IdTransaccion);

    /// <summary>Códigos de cuenta vivos de una línea con su origen.</summary>
    private Task<IReadOnlyList<(string Codigo, string Origen)>> CuentasAsync(int idLinea) => Bd.EjecutarAsync(s => s.ConsultarAsync(
        "SELECT (SELECT TOP 1 c.Codigo FROM CuentasContables AS c WHERE c.IdIdentidadContable = i.IdIdentidadContable) AS Codigo, i.Origen FROM ImputacionesLineaExtractoBancario AS i " +
        "WHERE i.IdLineaExtractoBancario = ? AND i.Estado <> 'DESCARTADA'", f => (f.Texto("Codigo")!.Trim(), f.Texto("Origen")!.Trim()), idLinea));

    [Fact]
    public async Task La_migracion_anade_la_marca_y_los_enlaces_y_repetirla_no_cambia_nada()
    {
        var bd = _copia.Bd();
        var esquema = await bd.EjecutarAsync(s => Task.FromResult(s.LeerEsquema()));
        Assert.True(esquema.ExisteColumna("MovimientosPayPal", "Marca") && esquema.ExisteColumna("MovimientosPayPal", "IdLineaExtractoBancario")
            && esquema.ExisteColumna("MovimientosPayPal", "IdLineaBanco") && esquema.ExisteColumna("ConexionesPayPal", "IdCuentaBancaria"));
        foreach (var paso in MigracionesPayPal.ExtractoPayPal.Pasos)
            Assert.True(await bd.EjecutarAsync(s => paso.YaAplicadoAsync(s, s.LeerEsquema())));
        Assert.Contains(MigracionesPayPal.ExtractoPayPal, CatalogoMigraciones.Todas);
    }

    [Fact]
    public async Task Marcar_cambia_la_clase_del_pago_pero_no_la_de_uno_que_ya_esta_en_el_extracto()
    {
        await PrepararAsync();
        var clases = ClasificadorPayPal.Clasificar([.. (await MovimientosAsync()).Values]);
        Assert.Equal((ClasePayPal.Empresa, ClasePayPal.Particular, ClasePayPal.Saldo), (clases["P1"].Clase, clases["P3"].Clase, clases["P4"].Clase));

        // Marcar la recarga marca su pago; quitar la marca vuelve a la regla.
        var m = await PayPal.MarcarAsync("T01", ["K3"], ClasificadorPayPal.MarcaEmpresa, _actor);
        Assert.True(m.EsCorrecto, m.Error?.ToString());
        Assert.Equal(1, m.Valor);
        var movs = await MovimientosAsync();
        Assert.Equal(ClasificadorPayPal.MarcaEmpresa, movs["P3"].Marca);
        Assert.Equal((ClasePayPal.Empresa, true), (ClasificadorPayPal.Clasificar([.. movs.Values])["P3"].Clase, ClasificadorPayPal.Clasificar([.. movs.Values])["P3"].Manual));
        Assert.True((await PayPal.MarcarAsync("T01", ["P3"], null, _actor)).EsCorrecto);
        Assert.Null((await MovimientosAsync())["P3"].Marca);
        Assert.Equal("PayPal.SinPago", (await PayPal.MarcarAsync("T01", ["NO-EXISTE"], ClasificadorPayPal.MarcaEmpresa, _actor)).Error!.Codigo);

        Assert.True((await Extracto.CrearAsync(_ctx)).EsCorrecto);
        var enExtracto = await PayPal.MarcarAsync("T01", ["P1"], ClasificadorPayPal.MarcaParticular, _actor);
        Assert.Equal("PayPal.YaEnExtracto", enExtracto.Error!.Codigo);
        Assert.Null((await MovimientosAsync())["P1"].Marca);
    }

    [Fact]
    public async Task El_extracto_de_PayPal_lleva_los_movimientos_de_empresa_una_sola_vez_con_su_572_y_su_555()
    {
        await PrepararAsync();
        var sim = await Extracto.SimularAsync("T01");
        Assert.Equal((8, 3, 3, 1, 1), (sim.Lineas, sim.Pagos, sim.Recargas, sim.Devoluciones, sim.Retiradas));

        var r = await Extracto.CrearAsync(_ctx);
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        Assert.Equal((8, "5720002"), (r.Valor.Lineas, r.Valor.CuentaContable));
        // Recargas desde el banco y retirada al banco: a la cuenta puente de traspasos (4); los tres pagos, por la palabra clave «PAYPAL» aún activa.
        Assert.Equal(7, r.Valor.ConCuenta);
        var movs = await MovimientosAsync();
        Assert.All(new[] { "P1", "R1", "P2", "R2", "P5", "R5", "D5", "W5" }, id => Assert.NotNull(movs[id].IdLineaExtracto));
        Assert.All(new[] { "P3", "K3", "P4" }, id => Assert.Null(movs[id].IdLineaExtracto));
        Assert.Equal([(ServicioLineasN43.CuentaPuentePredeterminada, ServicioLineasN43.OrigenTraspaso)], await CuentasAsync(movs["R1"].IdLineaExtracto!.Value));

        // La cuenta bancaria PayPal tiene su 555 de pendientes (5550002 libre: sufijo de la 572).
        var puente = await Bd.EjecutarAsync(s => s.EscalarAsync(
            "SELECT c.Codigo FROM (ConfiguracionesContablesCuentaBancaria AS cc INNER JOIN CuentasBancarias AS cb ON cc.IdCuentaBancaria = cb.IdCuentaBancaria) " +
            "INNER JOIN CuentasContables AS c ON c.IdIdentidadContable = cc.IdIdentidadCuentaPuente WHERE cb.EntidadOriginal = ?", ServicioExtractoPayPal.Entidad));
        Assert.Equal("5550002", (puente as string)?.Trim());

        // Repetir no duplica; un pago marcado de empresa después entra en el siguiente extracto.
        var otra = await Extracto.CrearAsync(_ctx);
        Assert.Equal((0, (int?)null), (otra.Valor.Lineas, otra.Valor.IdLote));
        Assert.True((await PayPal.MarcarAsync("T01", ["P3"], ClasificadorPayPal.MarcaEmpresa, _actor)).EsCorrecto);
        Assert.Equal(2, (await Extracto.CrearAsync(_ctx)).Valor.Lineas);
        Assert.Equal(1, await Bd.EjecutarAsync(async s => Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM CuentasBancarias WHERE EntidadOriginal = ?", ServicioExtractoPayPal.Entidad))));
    }

    [Fact]
    public async Task Reasignar_pasa_el_banco_a_traspaso_lleva_cuentas_a_PayPal_y_todo_cuadra()
    {
        var ids = await PrepararAsync();
        int L1 = ids[0], L3 = ids[1], L2 = ids[2], L4 = ids[3];
        var santanderAntes = await SaldoAsync("5720001");

        // Antes del extracto, esperan.
        var antes = await Reasignacion.SimularAsync("T01");
        Assert.Empty(antes.AReasignar);
        Assert.All(antes.Lineas, l => Assert.Equal(EstadoReasignacionPayPal.SinExtracto, l.Estado));

        Assert.True((await Extracto.CrearAsync(_ctx)).EsCorrecto);
        var sim = await Reasignacion.SimularAsync("T01");
        Assert.Equal(4, sim.AReasignar.Count);
        Assert.Equal("5VE22254269KL", sim.Mandato);
        Assert.True(sim.Lineas.Single(l => l.IdLinea == L2).PorImporte);
        Assert.True(sim.Lineas.Single(l => l.IdLinea == L2).EraPendiente);
        Assert.Equal(["PAYPAL"], sim.PalabrasQueSeDesactivan);

        var r = await Reasignacion.ReasignarAsync("T01", _actor);
        Assert.Empty(r.NoHechas);
        Assert.Empty(r.SinAsiento);
        Assert.Equal(4, r.Reasignadas.Count);
        Assert.True(r.PalabraMandatoCreada);
        Assert.Equal(1, r.PalabrasDesactivadas);

        // Invariantes: el diario cuadra; la 572 de PayPal y la cuenta puente a cero; el banco no deja PayPal en su 555.
        Assert.Equal(0m, await DescuadreAsync());
        Assert.Equal(0m, await SaldoAsync("5720002"));
        Assert.Equal(0m, await SaldoAsync(ServicioLineasN43.CuentaPuentePredeterminada));
        Assert.Equal(0m, await SaldoAsync("5550015"));
        // El banco solo cambia por L4, el abono de la retirada, que no tenía asiento y ahora sí (traspaso desde PayPal).
        Assert.Equal(santanderAntes + 30m, await SaldoAsync("5720001"));
        // Las cuentas pasan a PayPal: la 410 al pago; el gasto al pago y, en contra, a su devolución; el pendiente a la 555 de PayPal.
        Assert.Equal(24.19m, await SaldoAsync("4100001"));
        Assert.Equal(0m, await SaldoAsync("6290001"));
        Assert.Equal(50m, await SaldoAsync("5550002"));
        var movs = await MovimientosAsync();
        Assert.Equal([("4100001", ServicioReasignacionPayPal.OrigenPayPal)], await CuentasAsync(movs["P1"].IdLineaExtracto!.Value));
        Assert.Equal([("6290001", ServicioReasignacionPayPal.OrigenPayPal)], await CuentasAsync(movs["D5"].IdLineaExtracto!.Value));
        Assert.Equal([("5550002", CuentaPendientesN43.Origen)], await CuentasAsync(movs["P2"].IdLineaExtracto!.Value));
        foreach (var l in new[] { L1, L2, L3, L4 })
            Assert.Equal([(ServicioLineasN43.CuentaPuentePredeterminada, ServicioLineasN43.OrigenTraspaso)], await CuentasAsync(l));
        Assert.Equal((L1, L4), (movs["R1"].IdLineaBanco, movs["W5"].IdLineaBanco));

        // Palabras clave: la antigua desactivada (no borrada) y la del mandato, a la cuenta puente.
        var palabras = await Bd.EjecutarAsync(s => s.ConsultarAsync("SELECT PalabraClave, Activa, IdIdentidadContable FROM PalabrasClaveBancarias WHERE IdSociedad = ? ORDER BY PalabraClave",
            f => (f.Texto("PalabraClave"), f.Logico("Activa"), f.Entero("IdIdentidadContable")), "T01"));
        Assert.Equal([("5VE22254269KL", true, _identidades[ServicioLineasN43.CuentaPuentePredeterminada]), ("PAYPAL", false, _identidades["6290001"])], palabras);

        // Repetir no hace nada.
        var otra = await Reasignacion.SimularAsync("T01");
        Assert.Empty(otra.AReasignar);
        Assert.All(otra.Lineas, l => Assert.Equal(EstadoReasignacionPayPal.YaReasignada, l.Estado));
        Assert.False((await Reasignacion.ReasignarAsync("T01", _actor)).PalabraMandatoCreada);
        Assert.Equal(0m, await DescuadreAsync());
    }

    [Fact]
    public async Task El_cuadre_con_el_banco_encuentra_lo_que_falta_y_tras_reasignar_todo_cuadra()
    {
        var ids = await PrepararAsync();
        int L1 = ids[0], L4 = ids[3];
        var cuadre = new ServicioCuadrePayPal(Bd);
        // Antes del extracto: las cuatro parejas existen, pero sus recargas y la retirada no están en el extracto de PayPal.
        var antes = await cuadre.ComprobarAsync("T01", 2026);
        Assert.Empty(antes.Completas);
        Assert.Equal(4, antes.Descuadres.Count(d => d.Motivo == MotivoCuadrePayPal.SinExtracto));
        Assert.DoesNotContain(antes.Descuadres, d => d.SinPareja);

        Assert.True((await Extracto.CrearAsync(_ctx)).EsCorrecto);
        // Con el extracto y sin reasignar: las líneas del banco no son traspasos todavía (la L4, sin cuenta).
        var medio = await cuadre.ComprobarAsync("T01", 2026);
        Assert.Contains(medio.Descuadres, d => d.Motivo == MotivoCuadrePayPal.BancoSinTraspaso && d.IdLineaBanco == L1);

        Assert.Empty((await Reasignacion.ReasignarAsync("T01", _actor)).NoHechas);
        var r = await cuadre.ComprobarAsync("T01", 2026);
        Assert.True(r.Cuadra, string.Join(" | ", r.Descuadres.Select(d => d.Texto)));
        Assert.Equal(["R1", "R2", "R5", "W5"], r.Completas.Select(p => p.Movimiento.IdTransaccion).Order());
        Assert.Equal(L4, r.Completas.Single(p => p.Movimiento.IdTransaccion == "W5").Banco.Id);
        var s = r.Saldos!;
        Assert.Equal((0m, 0m, "5720002", 0m, 0), (s.Puente, s.PuentePayPal, s.Codigo572, s.Cuenta572, s.LineasPayPalSinAsiento));

        // Un cargo de PayPal nuevo en el banco sin recarga: queda descolgado.
        var bytes = new FicheroSintetico().Cuenta("0049", "1500", "0012345678", new DateTime(2026, 2, 18), new DateTime(2026, 2, 18), 925.81m, "EMPRESA FICTICIA",
            M(18, 9.99m, true, "RECIBO PAYPAL EUROPE 5VE22254269KL 1000000000099/PAYPAL")).Bytes();
        Assert.Equal(VeredictoImportacion.Importable, (await new ServicioImportacionN43(Bd).ImportarAsync(_ctx, bytes, "banco-3.n43", null, _actor)).Veredicto);
        var d = Assert.Single((await cuadre.ComprobarAsync("T01", 2026)).Descuadres);
        Assert.Equal((MotivoCuadrePayPal.CargoSinRecarga, 9.99m), (d.Motivo, d.Importe));
    }

    [Fact]
    public async Task Lineas_N43_marca_las_recargas_de_PayPal_y_las_enlaza_con_su_linea_del_banco_y_su_pago()
    {
        var ids = await PrepararAsync();
        int L1 = ids[0], L4 = ids[3];
        Assert.True((await Extracto.CrearAsync(_ctx)).EsCorrecto);
        Assert.Empty((await Reasignacion.ReasignarAsync("T01", _actor)).NoHechas);
        var movs = await MovimientosAsync();
        var lineas = (await new ConsultaLineasN43(Bd).LineasAsync("T01", [2026])).ToDictionary(l => l.Id);
        int R1 = movs["R1"].IdLineaExtracto!.Value, P1 = movs["P1"].IdLineaExtracto!.Value, W5 = movs["W5"].IdLineaExtracto!.Value;
        Assert.Equal(4, lineas.Values.Count(l => l.EsTraspasoPayPal));
        Assert.True(lineas[R1].EsTraspasoPayPal && lineas[W5].EsTraspasoPayPal);
        Assert.False(lineas[P1].EsTraspasoPayPal || lineas[L1].EsTraspasoPayPal);
        Assert.Equal([R1], lineas[L1].CompanerasPayPal);
        Assert.Equal([R1], lineas[P1].CompanerasPayPal);
        Assert.Equal([W5], lineas[L4].CompanerasPayPal);
        Assert.DoesNotContain(lineas.Values.Where(FiltroLineasN43.Ninguno.Cumple), l => l.EsTraspasoPayPal);
    }

    [Fact]
    public async Task La_parte_pagada_con_saldo_va_a_la_cuenta_de_socios_y_la_572_de_PayPal_queda_a_cero()
    {
        await PrepararAsync();
        var socios = await new CatalogoCuentasAccess(Bd).AltaAsync(_ctx, new AltaCuenta(ServicioExtractoPayPal.CuentaSociosPorDefecto, "Socios ficticios"));
        Assert.True(socios.EsCorrecto, socios.Error?.ToString());
        // Un pago de 20,57 que PayPal cubrió con 15,89 del banco y 4,68 de saldo; su cargo en el banco, con la 629 y contabilizado.
        await PayPal.GuardarAsync("T01", LectorTransaccionesPayPal.LeerPagina(PayPalTests.Pagina(1,
            T("P6", "14", "T0006", "-20.57"), T("R6", "14", "T0300", "15.89", "P6", "1000000000006"))).Movimientos);
        var bytes = new FicheroSintetico().Cuenta("0049", "1500", "0012345678", new DateTime(2026, 2, 15), new DateTime(2026, 2, 15), 925.81m, "EMPRESA FICTICIA",
            M(15, 15.89m, true, "RECIBO PAYPAL EUROPE 5VE22254269KL 1000000000006/PAYPAL")).Bytes();
        Assert.Equal(VeredictoImportacion.Importable, (await new ServicioImportacionN43(Bd).ImportarAsync(_ctx, bytes, "banco-2.n43", null, _actor)).Veredicto);
        var L5 = await Bd.EjecutarAsync(async s => Convert.ToInt32(await s.EscalarAsync("SELECT MAX(IdLineaExtractoBancario) FROM LineasExtractoBancario"), CultureInfo.InvariantCulture));
        Assert.Empty((await new ServicioLineasN43(Bd).AsignarCuentaAsync("T01", [L5], _identidades["6290001"], _actor)).Rechazadas);
        Assert.Empty((await new ServicioConciliacionN43(Bd).ContabilizarLineasAsync("T01", [L5], _actor)).Rechazadas);

        var sim = await Extracto.SimularAsync("T01");
        Assert.Equal((1, 4.68m, "5510001"), (sim.Socios, sim.ImporteSocios, sim.CuentaSocios));
        var r = await Extracto.CrearAsync(_ctx);
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        Assert.Equal((10, 1), (r.Valor.Lineas, r.Valor.Socios));
        Assert.Contains("contra la 5510001 de socios por 4,68 €", r.Valor.Texto);
        var linea = await Bd.EjecutarAsync(s => s.ConsultarPrimeroAsync(
            "SELECT IdLineaExtractoBancario, Sentido, Importe FROM LineasExtractoBancario WHERE ConceptoCompleto LIKE ?",
            f => (Id: f.Entero("IdLineaExtractoBancario"), Sentido: f.Texto("Sentido"), Importe: f.Decimal("Importe")), ServicioExtractoPayPal.ConceptoSocios + "%"));
        Assert.Equal(("H", 4.68m), (linea.Sentido, linea.Importe));
        Assert.Equal([("5510001", ServicioReasignacionPayPal.OrigenPayPal)], await CuentasAsync(linea.Id));

        // Repetir no compensa otra vez.
        var otra = await Extracto.CrearAsync(_ctx);
        Assert.Equal((0, 0, (int?)null), (otra.Valor.Lineas, otra.Valor.Socios, otra.Valor.IdLote));

        var re = await Reasignacion.ReasignarAsync("T01", _actor);
        Assert.Empty(re.NoHechas);
        Assert.Empty(re.SinAsiento);
        // Invariantes: el diario cuadra; la 572 de PayPal y la cuenta puente a cero; los socios ponen los 4,68 (haber); el gasto, el pago entero.
        Assert.Equal(0m, await DescuadreAsync());
        Assert.Equal(0m, await SaldoAsync("5720002"));
        Assert.Equal(0m, await SaldoAsync(ServicioLineasN43.CuentaPuentePredeterminada));
        Assert.Equal(-4.68m, await SaldoAsync("5510001"));
        Assert.Equal(20.57m, await SaldoAsync("6290001"));
    }

    [Fact]
    public async Task Un_pago_con_saldo_avisa_al_buscarlo_por_importe()
    {
        await PrepararAsync();
        var avisos = await new PagosConSaldoPayPal(Bd).BuscarAsync("T01", 7.50m, conDecimales: true);
        var a = Assert.Single(avisos);
        Assert.Equal("P4", a.IdTransaccion);
        Assert.StartsWith("Pagado con saldo de PayPal el 07/02/2026 a Comercio Ficticio SL, 7,50 €: no hay cargo en el banco", a.Aviso);
        Assert.Empty(await new PagosConSaldoPayPal(Bd).BuscarAsync("T01", 24.19m, conDecimales: true));
        Assert.Single(await new PagosConSaldoPayPal(Bd).BuscarAsync("T01", 7m, conDecimales: false));
    }

    /// <summary>
    /// Facturas de compra del 07/02/2026 alrededor del pago con saldo P4 (7,50 €): una sin total (borrador a medias, como las que hay en
    /// producción) y la buena, F-750.
    /// </summary>
    private Task FacturasCompraAsync() => Bd.EjecutarAsync(async s =>
    {
        const string Sql = "INSERT INTO FacturasCompra (Sociedad, Ejercicio, IdSociedadEjercicio, CuentaContableProveedor, NumeroFactura, Fecha, ImporteTotal, Carpeta, NIF, MD5, " +
            "Pagada, Exportada, Duplicada, InversionSujetoPasivo) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)";
        await s.EjecutarAsync(Sql, "T01", "2026", 9001, "4100001", null, new DateTime(2026, 2, 7), null, "Ficticio", "A00000000", "SIN-TOTAL", false, false, false, false);
        return await s.EjecutarAsync(Sql, "T01", "2026", 9001, "4100001", "F-750", new DateTime(2026, 2, 7), 7.50m, "Ficticio", "A00000000", "F-750", false, false, false, false);
    });

    [Fact]
    public async Task Una_factura_de_compra_sin_total_no_rompe_la_busqueda_por_importe_ni_la_factura_que_encaja()
    {
        await PrepararAsync();
        await FacturasCompraAsync();
        var conSaldo = new PagosConSaldoPayPal(Bd);
        var a = Assert.Single(await conSaldo.BuscarAsync("T01", 7.50m, conDecimales: true));
        Assert.Equal("F-750", a.Factura?.Numero);
        var facturas = await conSaldo.FacturasAsync("T01", await PayPal.MovimientosAsync("T01"));
        Assert.Equal("F-750", facturas["P4"].Numero);
    }

    private sealed class DialogosPayPal : IDialogosBancos
    {
        public List<string> Avisos { get; } = [];
        public MovimientosPayPalVM? Vista { get; private set; }
        public int Preguntar(string titulo, string mensaje, IReadOnlyList<string>? detalles, params OpcionMensaje[] opciones) { Avisos.Add($"{titulo}: {mensaje}"); return 0; }
        public string? ElegirFichero() => null;
        public string? PedirTexto(string titulo, string explicacion, string etiqueta, string textoBoton) => null;
        public bool DarDeAlta(IReadOnlyList<AltaCuentaVM> altas) => false;
        public void AbrirArchivo(string ruta) { }
        public void VerMovimientosPayPal(MovimientosPayPalVM vm) => Vista = vm;
    }

    /// <summary>«Descargar PayPal…» de la pantalla Bancos con un movimiento nuevo (P6) y los servicios contables sobre <paramref name="bdFacturas"/>.</summary>
    private async Task<(DialogosPayPal Dialogos, List<string> Barra, List<string> Registrados)> DescargarEnBancosAsync(IBaseDatos bdFacturas)
    {
        var cliente = new PayPalTests.ClienteFalso
        {
            Responder = (_, _) =>
            {
                var (movimientos, total) = LectorTransaccionesPayPal.LeerPagina(PayPalTests.Pagina(1, T("P6", "15", "T0003", "-12.00")));
                return new PaginaPayPal(movimientos, total);
            },
        };
        var paypal = new ServicioPayPal(Bd, cliente, () => new DateTime(2026, 2, 20, 9, 0, 0, DateTimeKind.Utc));
        var dialogos = new DialogosPayPal();
        List<string> barra = [], registrados = [];
        var vm = new BancosVM(new ServicioImportacionN43(Bd), new ConsultaBancos(Bd), dialogos, new ContextoBancos(_ctx, "Sociedad sintética", _actor, barra.Add)
        {
            RegistrarError = (ex, donde) => { registrados.Add($"{donde}: {ex.GetType().Name}"); return null; },
        }, null, paypal, new ServiciosContablesPayPal(Extracto, Reasignacion, new PagosConSaldoPayPal(bdFacturas)));
        await vm.DescargarPayPalAsync();
        return (dialogos, barra, registrados);
    }

    [Fact]
    public async Task Descargar_con_una_factura_de_compra_sin_total_guarda_y_ensena_la_factura_que_encaja()
    {
        await PrepararAsync();
        await FacturasCompraAsync();
        var (dialogos, _, registrados) = await DescargarEnBancosAsync(Bd);
        Assert.Empty(dialogos.Avisos);
        Assert.Empty(registrados);
        Assert.True((await MovimientosAsync()).ContainsKey("P6"));
        var vista = Assert.IsType<MovimientosPayPalVM>(dialogos.Vista);
        Assert.StartsWith("F-750 del 07/02/2026", vista.Todas.Single(f => f.Datos.IdTransaccion == "P4").Factura);
    }

    [Fact]
    public async Task Si_no_se_puede_buscar_la_factura_que_encaja_la_descarga_se_guarda_igual_y_se_registra()
    {
        await PrepararAsync();
        var rota = new ProConta.Datos.Persistencia.Access.BaseDatosAccess(Path.Combine(BdPruebas.CarpetaTemporal(), "no-existe.accdb"));
        var (dialogos, barra, registrados) = await DescargarEnBancosAsync(rota);
        Assert.Empty(dialogos.Avisos);
        Assert.True((await MovimientosAsync()).ContainsKey("P6"));
        var vista = Assert.IsType<MovimientosPayPalVM>(dialogos.Vista);
        Assert.All(vista.Todas, f => Assert.Equal("", f.Factura));
        Assert.StartsWith("PayPal: buscar la factura de compra", Assert.Single(registrados));
        Assert.Contains(barra, b => b.Contains("«Factura que encaja» queda vacía", StringComparison.Ordinal));
    }
}
