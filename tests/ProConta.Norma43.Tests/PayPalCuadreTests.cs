using ProConta.Norma43.Lineas;
using ProConta.Norma43.PayPal;

namespace ProConta.Norma43.Tests;

/// <summary>
/// Cuadre de PayPal con el banco y recargas ocultas en Líneas N43 (norma43/integracion-con-paypal 2026-12-06 09:05), sin BD: la regla de las
/// parejas (completa, recarga sin banco, banco sin recarga, importes distintos, un lado contabilizado y otro no, retirada sin abono, banco sin
/// traspaso, compensación con socios pendiente), los enlaces de las recargas con su línea del banco y su pago, el filtro que las oculta y su
/// contabilización con la pareja. Datos inventados.
/// </summary>
[Trait("Area", "Norma43")]
public sealed class PayPalCuadreTests
{
    private static readonly DateTime Desde = new(2026, 1, 1);
    private const string Puente = "5729999";

    private static MovimientoPayPal M(string id, int dia, string evento, decimal importe, string? referencia = null, string? banco = null, int? linea = null, int? lineaBanco = null,
        string? nombre = "Comercio Ficticio SL") =>
        new(id, new DateTime(2026, 2, dia, 10, 0, 0), null, evento, "S", importe, "EUR", null, importe, referencia, null, banco, null, nombre, null, null, null, null, "")
        { IdLineaExtracto = linea, IdLineaBanco = lineaBanco };

    private static LineaBancoCuadre B(int id, int dia, decimal importe, string concepto, bool cargo = true, bool contabilizada = true, bool traspaso = true) =>
        new(id, new DateTime(2026, 2, dia), cargo ? "D" : "H", importe, concepto, "Banco ficticio", contabilizada, traspaso ? (cargo ? importe : -importe) : 0m,
            traspaso ? Puente : "6290001");

    private static LineaPayPalCuadre P(int id, decimal importe, bool abono = true, bool contabilizada = true, bool traspaso = true) =>
        new(id, abono ? "H" : "D", importe, contabilizada, traspaso ? (abono ? -importe : importe) : 0m, traspaso ? Puente : "");

    /// <summary>Un pago de empresa de 24,19 € con su recarga (línea 101 del extracto de PayPal) y su cargo en el banco (línea 1), todo contabilizado.</summary>
    private static (List<MovimientoPayPal> Movs, List<LineaBancoCuadre> Banco, Dictionary<int, LineaPayPalCuadre> PayPal) Base() => (
        [M("P1", 1, "T0003", -24.19m, linea: 100), M("R1", 1, "T0300", 24.19m, "P1", "1000000000001", 101, 1)],
        [B(1, 2, 24.19m, "RECIBO PAYPAL EUROPE 5VE22254269KL 1000000000001/PAYPAL")],
        new() { [100] = P(100, 24.19m, abono: false, traspaso: false), [101] = P(101, 24.19m) });

    private static ResultadoCuadrePayPal Comprobar(List<MovimientoPayPal> movs, List<LineaBancoCuadre> banco, Dictionary<int, LineaPayPalCuadre> paypal,
        IReadOnlyDictionary<string, decimal>? compensado = null) =>
        ReglaCuadrePayPal.Comprobar(new EntradaCuadrePayPal(movs, banco, paypal, Desde, compensado));

    [Fact]
    public void Una_pareja_completa_cuadra()
    {
        var (movs, banco, paypal) = Base();
        var r = Comprobar(movs, banco, paypal);
        Assert.True(r.Cuadra, string.Join(" | ", r.Descuadres.Select(d => d.Texto)));
        var p = Assert.Single(r.Completas);
        Assert.Equal(("R1", 1, false), (p.Movimiento.IdTransaccion, p.Banco.Id, p.PorImporte));
        Assert.StartsWith("PayPal cuadra con el banco: 1 pareja completa", r.Texto);
    }

    [Fact]
    public void Sin_enlace_de_la_reasignacion_la_pareja_se_forma_por_la_referencia_o_por_importe_y_fecha()
    {
        var (movs, _, paypal) = Base();
        movs[1] = movs[1] with { IdLineaBanco = null };
        Assert.Single(Comprobar(movs, [B(1, 2, 24.19m, "RECIBO PAYPAL EUROPE 5VE22254269KL 1000000000001/PAYPAL")], paypal).Completas);
        // Texto cortado sin referencia (cargos de enero): por importe y fecha.
        var r = Comprobar(movs, [B(1, 3, 24.19m, "RECIBO PayPal Europe MANDATO 5VE22254269KL, DE")], paypal);
        Assert.True(Assert.Single(r.Completas).PorImporte);
    }

    [Fact]
    public void Una_recarga_sin_cargo_en_el_banco_queda_descolgada_con_que_hacer()
    {
        var (movs, _, paypal) = Base();
        var r = Comprobar(movs, [], paypal);
        var d = Assert.Single(r.Descuadres);
        Assert.Equal((MotivoCuadrePayPal.RecargaSinBanco, true, 24.19m, (int?)101, "R1"), (d.Motivo, d.SinPareja, d.Importe, d.IdLineaPayPal, d.IdTransaccion));
        Assert.Contains("1000000000001", d.Que);
        Assert.Contains("Importa el Norma 43", d.QueHacer);
        Assert.False(r.Cuadra);
    }

    [Fact]
    public void Un_cargo_de_PayPal_del_banco_sin_recarga_queda_descolgado()
    {
        var (movs, banco, paypal) = Base();
        banco.Add(B(2, 9, 50.00m, "RECIBO PAYPAL EUROPE 5VE22254269KL 1000000000009/PAYPAL", traspaso: false));
        var d = Assert.Single(Comprobar(movs, banco, paypal).Descuadres);
        Assert.Equal((MotivoCuadrePayPal.CargoSinRecarga, (int?)2), (d.Motivo, d.IdLineaBanco));
        Assert.Contains("Descargar PayPal", d.QueHacer);
        // Antes de la fecha de la conexión no se comprueba.
        Assert.Empty(ReglaCuadrePayPal.Comprobar(new EntradaCuadrePayPal(movs, banco, paypal, new DateTime(2026, 2, 10))).Descuadres.Where(x => x.IdLineaBanco == 2));
    }

    [Fact]
    public void Una_recarga_posterior_al_ultimo_extracto_del_banco_espera_y_no_es_descuadre()
    {
        var (movs, _, paypal) = Base();
        // Último movimiento importado del banco: 05/02; la recarga es del 01/02 y su cargo puede llegar hasta el 11/02.
        var r = ReglaCuadrePayPal.Comprobar(new EntradaCuadrePayPal(movs, [], paypal, Desde, null, new DateTime(2026, 2, 5)));
        Assert.True(r.Cuadra, string.Join(" | ", r.Descuadres.Select(d => d.Texto)));
        var e = Assert.Single(r.Esperan);
        Assert.Equal((MotivoCuadrePayPal.EsperaExtractoBanco, "R1"), (e.Motivo, e.IdTransaccion));
        Assert.Contains("05/02/2026", e.Que);
        Assert.Contains("espera al extracto del banco", r.Texto);
        Assert.Equal(-24.19m, r.PuenteEnEspera);
        // Con el banco importado hasta pasado el margen, ya es un descuadre.
        r = ReglaCuadrePayPal.Comprobar(new EntradaCuadrePayPal(movs, [], paypal, Desde, null, new DateTime(2026, 2, 28)));
        Assert.Equal(MotivoCuadrePayPal.RecargaSinBanco, Assert.Single(r.Descuadres).Motivo);
        Assert.Empty(r.Esperan);
    }

    [Fact]
    public void Una_compra_con_tarjeta_a_traves_de_PayPal_tiene_por_pareja_su_cargo_en_tarjeta()
    {
        var (movs, banco, paypal) = Base();
        movs.Add(M("T1", 3, "T0700", -2.69m, linea: 102));
        paypal[102] = P(102, 2.69m, abono: false, traspaso: false);
        banco.Add(B(3, 5, 2.69m, "COMPRA PAYPAL *COMERCIO FICTICIO, TARJETA 0000", traspaso: false));
        var r = Comprobar(movs, banco, paypal);
        Assert.True(r.Cuadra, string.Join(" | ", r.Descuadres.Select(d => d.Texto)));
        Assert.Contains(r.Completas, p => p.Movimiento.IdTransaccion == "T1" && p.Banco.Id == 3);
        // Si va a la cuenta puente, nada la compensa.
        banco[1] = B(3, 5, 2.69m, "COMPRA PAYPAL *COMERCIO FICTICIO, TARJETA 0000");
        var d = Assert.Single(Comprobar(movs, banco, paypal).Descuadres);
        Assert.Equal((MotivoCuadrePayPal.PuenteNoCompensa, (int?)3, "T1"), (d.Motivo, d.IdLineaBanco, d.IdTransaccion));
    }

    [Fact]
    public void Importes_distintos_no_cuadran()
    {
        var (movs, _, paypal) = Base();
        var r = Comprobar(movs, [B(1, 2, 24.91m, "RECIBO PAYPAL EUROPE 5VE22254269KL 1000000000001/PAYPAL")], paypal);
        Assert.Contains(r.Descuadres, d => d.Motivo == MotivoCuadrePayPal.ImporteDistinto && d.IdLineaBanco == 1 && d.IdLineaPayPal == 101);
        Assert.Empty(r.Completas);
    }

    [Fact]
    public void Un_lado_contabilizado_y_el_otro_no_no_cuadra()
    {
        var (movs, banco, paypal) = Base();
        paypal[101] = P(101, 24.19m, contabilizada: false);
        var d = Assert.Single(Comprobar(movs, banco, paypal).Descuadres);
        Assert.Equal(MotivoCuadrePayPal.UnLadoContabilizado, d.Motivo);
        Assert.Contains("contabiliza también su pareja de PayPal", d.QueHacer);
        // Ninguno contabilizado: cuadra (falta contabilizar, pero no está descuadrado).
        Assert.True(Comprobar(movs, [B(1, 2, 24.19m, "RECIBO PAYPAL EUROPE 5VE22254269KL 1000000000001/PAYPAL", contabilizada: false)], paypal).Cuadra);
    }

    [Fact]
    public void Una_linea_del_banco_sin_reasignar_a_traspaso_no_cuadra()
    {
        var (movs, _, paypal) = Base();
        var d = Assert.Single(Comprobar(movs, [B(1, 2, 24.19m, "RECIBO PAYPAL EUROPE 5VE22254269KL 1000000000001/PAYPAL", traspaso: false)], paypal).Descuadres);
        Assert.Equal(MotivoCuadrePayPal.BancoSinTraspaso, d.Motivo);
        Assert.Contains("6290001", d.Que);
        Assert.Contains("Reasignar líneas de PayPal del banco", d.QueHacer);
    }

    [Fact]
    public void Una_recarga_de_empresa_fuera_del_extracto_no_cuadra()
    {
        var (movs, _, _) = Base();
        movs[0] = movs[0] with { IdLineaExtracto = null };
        movs[1] = movs[1] with { IdLineaExtracto = null };
        var r = Comprobar(movs, [B(1, 2, 24.19m, "RECIBO PAYPAL EUROPE 5VE22254269KL 1000000000001/PAYPAL", traspaso: false)], []);
        Assert.Equal(MotivoCuadrePayPal.SinExtracto, Assert.Single(r.Descuadres).Motivo);
    }

    [Fact]
    public void Una_retirada_sin_abono_en_el_banco_queda_descolgada_y_con_abono_cuadra()
    {
        // Pago de 30 € devuelto (D5) y retirado al banco (W5).
        var movs = new List<MovimientoPayPal>
        {
            M("P5", 3, "T0003", -30m, linea: 200), M("R5", 3, "T0300", 30m, "P5", "1000000000005", 201, 5),
            M("D5", 8, "T1107", 30m, "P5", linea: 202), M("W5", 10, "T0403", -30m, "P5", "YYW0000000000005", 203),
        };
        var paypal = new Dictionary<int, LineaPayPalCuadre>
        {
            [200] = P(200, 30m, abono: false, traspaso: false), [201] = P(201, 30m), [202] = P(202, 30m, traspaso: false), [203] = P(203, 30m, abono: false),
        };
        var banco = new List<LineaBancoCuadre> { B(5, 4, 30m, "RECIBO PAYPAL EUROPE 5VE22254269KL 1000000000005/PAYPAL") };
        var d = Assert.Single(Comprobar(movs, banco, paypal).Descuadres);
        Assert.Equal((MotivoCuadrePayPal.RetiradaSinBanco, "W5"), (d.Motivo, d.IdTransaccion));
        // Con su abono (por la referencia, o por importe y fecha si el texto no la trae), cuadra.
        Assert.True(Comprobar(movs, [.. banco, B(6, 12, 30m, "PPLXLU02.PAYPAL YYW0000000000005", cargo: false)], paypal).Cuadra);
        var porImporte = Comprobar(movs, [.. banco, B(6, 12, 30m, "TRANSFERENCIA PAYPAL EUROPE", cargo: false)], paypal);
        Assert.True(porImporte.Cuadra, string.Join(" | ", porImporte.Descuadres.Select(x => x.Texto)));
        Assert.True(porImporte.Completas.Single(p => p.Movimiento.IdTransaccion == "W5").PorImporte);
        // Un abono de PayPal sin retirada.
        Assert.Contains(Comprobar(movs, [.. banco, B(7, 20, 12m, "PPLXLU02.PAYPAL YYW0000000000099", cargo: false)], paypal).Descuadres,
            x => x.Motivo == MotivoCuadrePayPal.AbonoSinRetirada && x.IdLineaBanco == 7);
    }

    [Fact]
    public void La_cuenta_puente_que_no_se_compensa_y_la_compensacion_con_socios_pendiente_se_avisan()
    {
        var (movs, banco, paypal) = Base();
        paypal[101] = paypal[101] with { Puente = -20m };
        Assert.Equal(MotivoCuadrePayPal.PuenteNoCompensa, Assert.Single(Comprobar(movs, banco, paypal).Descuadres).Motivo);

        // Pago de 20,57 cubierto con 15,89 del banco: falta compensar 4,68 con la cuenta de socios; ya compensado, cuadra.
        var (m2, b2, p2) = Base();
        m2 = [M("P6", 14, "T0006", -20.57m, linea: 300), M("R6", 14, "T0300", 15.89m, "P6", "1000000000006", 301, 6)];
        b2 = [B(6, 15, 15.89m, "RECIBO PAYPAL EUROPE 5VE22254269KL 1000000000006/PAYPAL")];
        p2 = new() { [300] = P(300, 20.57m, abono: false, traspaso: false), [301] = P(301, 15.89m) };
        var d = Assert.Single(Comprobar(m2, b2, p2).Descuadres);
        Assert.Equal((MotivoCuadrePayPal.SinCompensarSocios, 4.68m, "P6"), (d.Motivo, d.Importe, d.IdTransaccion));
        Assert.True(Comprobar(m2, b2, p2, new Dictionary<string, decimal> { ["P6"] = 4.68m }).Cuadra);
    }

    // ---------- Líneas N43: recargas ocultas y contabilizadas con su pareja ----------

    [Fact]
    public void Las_recargas_y_retiradas_se_enlazan_con_su_linea_del_banco_y_la_recarga_con_su_pago()
    {
        var (traspasos, companeras) = EnlacePayPalN43.Calcular(
        [
            new("P1", null, "T0003", 100, null), new("R1", "P1", "T0300", 101, 1),
            new("D5", "P5", "T1107", 202, null), new("P5", null, "T0003", 200, null), new("W5", "P5", "T0403", 203, 6),
            new("R7", "P7", "T0300", 301, null),
        ]);
        Assert.Equal([101, 203, 301], traspasos.Order());
        Assert.Equal([101], companeras[1]);
        Assert.Equal([101], companeras[100]);
        Assert.Equal([203], companeras[6]);
        // La retirada no va con el pago, solo con su abono en el banco.
        Assert.False(companeras.ContainsKey(200));
    }

    private static LineaN43 L(int id, bool cuenta, int? asiento = null, bool paypal = false, IReadOnlyList<int>? companeras = null, bool cerrado = false) =>
        new(id, 1, 1, "Banco", "0049 1500 0012345678", "0049", new DateTime(2026, 2, id % 28 + 1), new DateTime(2026, 2, id % 28 + 1), 2026, cerrado, "D", 10m, "99", "PAYPAL", null, null, null,
            "5720001", "Banco", cuenta ? [new DestinoLineaN43(10, Puente, "Traspasos", 10m, "TRASPASO", null, null)] : [], asiento, true, null)
        { EsTraspasoPayPal = paypal, CompanerasPayPal = companeras ?? [] };

    [Fact]
    public void El_filtro_oculta_las_recargas_de_PayPal_salvo_que_se_pidan()
    {
        var recarga = L(101, true, paypal: true);
        var banco = L(1, true, companeras: [101]);
        Assert.False(FiltroLineasN43.Ninguno.Cumple(recarga));
        Assert.True(FiltroLineasN43.Ninguno.Cumple(banco));
        var ver = new FiltroLineasN43(VerTraspasosPayPal: true);
        Assert.True(ver.Cumple(recarga));
        Assert.Contains(("paypal", "Con recargas y retiradas de PayPal"), ver.Fichas());
        Assert.Equal(FiltroLineasN43.Ninguno, ver.Sin("paypal"));
        // Las pendientes que se ven con los filtros no incluyen las recargas ocultas.
        Assert.Equal([1], AccionesLineasN43.ParaContabilizarPendientes(new[] { recarga, banco }.Where(FiltroLineasN43.Ninguno.Cumple)).Select(l => l.Id));
    }

    [Fact]
    public void Contabilizar_una_linea_suma_sus_recargas_de_PayPal_con_cuenta_y_sin_asiento()
    {
        var lineas = new[]
        {
            L(1, true, companeras: [101]), L(101, true, paypal: true),
            L(2, true, companeras: [102]), L(102, true, asiento: 55, paypal: true),
            L(3, true, companeras: [103]), L(103, false, paypal: true),
            L(4, true, companeras: [104]), L(104, true, paypal: true, cerrado: true),
        }.ToDictionary(l => l.Id);
        Assert.Equal([1, 101], AccionesLineasN43.ConCompanerasPayPal([1], lineas));
        // Ya contabilizada, sin cuenta o de un ejercicio cerrado: no se toca.
        Assert.Equal([2, 3, 4], AccionesLineasN43.ConCompanerasPayPal([2, 3, 4], lineas));
        Assert.Equal([1, 101], AccionesLineasN43.ConCompanerasPayPal([1, 101], lineas));
    }
}
