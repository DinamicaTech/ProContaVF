using ProConta.Norma43.PayPal;

namespace ProConta.Norma43.Tests;

/// <summary>
/// Integración con PayPal, entrega 2 (norma43/integracion-con-paypal 2026-12-05 10:58): la regla de empresa (banco, tarjeta, saldo y marca a
/// mano), qué entra en el extracto, el mandato SEPA, el cruce de las líneas del banco con PayPal, el reparto de importes y la factura que encaja
/// con un pago. Datos inventados.
/// </summary>
[Trait("Area", "Norma43")]
public sealed class PayPalContabilidadTests
{
    private static IReadOnlyList<MovimientoPayPal> Leer(params string[] transacciones) =>
        LectorTransaccionesPayPal.LeerPagina(PayPalTests.Pagina(1, transacciones)).Movimientos;

    private static string T(string id, string dia, string evento, string importe, string? referencia = null, string? banco = null, string estado = "S",
        string moneda = "EUR", string? nombre = "Comercio Ficticio SL") =>
        PayPalTests.Transaccion(id, $"2026-02-{dia}T10:00:00+0000", evento, importe, moneda, referencia, banco, nombre, estado);

    /// <summary>Un pago de cada clase: banco (con devolución y retirada), banco en parte con saldo, tarjeta, tarjeta y saldo, saldo, y un cobro.</summary>
    private static IReadOnlyList<MovimientoPayPal> Muestra() => Leer(
        T("P1", "01", "T0003", "-24.19"), T("R1", "01", "T0300", "24.19", "P1", "1000000000001"),
        T("D1", "03", "T1107", "24.19", "P1"), T("W1", "04", "T0403", "-24.19", "P1", "YYW0000000000001"),
        T("P2", "05", "T0006", "-20.57"), T("R2", "05", "T0300", "15.89", "P2", "1000000000002"),
        T("P3", "06", "T0003", "-10.00"), T("K3", "06", "T0700", "10.00", "P3"),
        T("P4", "07", "T0003", "-12.00"), T("K4", "07", "T0700", "5.00", "P4"),
        T("P5", "08", "T0003", "-4.99"),
        T("C6", "09", "T0011", "5.00"),
        T("V7", "10", "T0003", "-3.00", estado: "V"));

    [Fact]
    public void Banco_es_de_empresa_tarjeta_particular_y_sin_recarga_pagado_con_saldo()
    {
        var c = ClasificadorPayPal.Clasificar(Muestra());
        Assert.Equal(ClasePayPal.Empresa, c["P1"].Clase);
        Assert.False(c["P1"].EnParteConSaldo);
        Assert.Equal((ClasePayPal.Empresa, true), (c["P2"].Clase, c["P2"].EnParteConSaldo));
        Assert.Equal(ClasePayPal.Particular, c["P3"].Clase);
        // Tarjeta y saldo a la vez: particular (la tarjeta manda).
        Assert.Equal(ClasePayPal.Particular, c["P4"].Clase);
        Assert.Contains("en parte con saldo", c["P4"].Motivo);
        Assert.Equal(ClasePayPal.Saldo, c["P5"].Clase);
        Assert.Equal("Pagado con saldo", c["P5"].Texto);
        Assert.Equal(ClasePayPal.Cobro, c["C6"].Clase);
        // Un pago anulado no es un pago saliente.
        Assert.Equal(ClasePayPal.Otro, c["V7"].Clase);
    }

    [Fact]
    public void Lo_que_cuelga_de_un_pago_toma_su_clase_y_solo_lo_de_empresa_va_al_extracto()
    {
        var c = ClasificadorPayPal.Clasificar(Muestra());
        Assert.All(new[] { "P1", "R1", "D1" }, id => Assert.Equal((ClasePayPal.Empresa, "P1", true), (c[id].Clase, c[id].IdPago, c[id].VaAlExtracto)));
        Assert.StartsWith("Cuelga de un pago", c["R1"].Motivo);
        Assert.Equal((ClasePayPal.Particular, false), (c["K3"].Clase, c["K3"].VaAlExtracto));
        Assert.False(c["P5"].VaAlExtracto);
        Assert.False(c["C6"].VaAlExtracto);
    }

    [Fact]
    public void La_marca_a_mano_manda_sobre_la_regla()
    {
        var movs = Muestra().Select(m => m.IdTransaccion switch
        {
            "P1" => m with { Marca = ClasificadorPayPal.MarcaParticular },
            "P3" => m with { Marca = ClasificadorPayPal.MarcaEmpresa },
            "P5" => m with { Marca = "empresa" },
            _ => m,
        }).ToList();
        var c = ClasificadorPayPal.Clasificar(movs);
        Assert.Equal((ClasePayPal.Particular, true, false), (c["P1"].Clase, c["P1"].Manual, c["R1"].VaAlExtracto));
        Assert.Equal((ClasePayPal.Empresa, true, true), (c["P3"].Clase, c["P3"].Manual, c["K3"].VaAlExtracto));
        Assert.Equal("Empresa (a mano)", c["P5"].Texto);
    }

    [Fact]
    public void Entran_en_el_extracto_los_completados_en_euros_y_los_demas_esperan_con_su_motivo()
    {
        var movs = Leer(
            T("P1", "01", "T0003", "-24.19"), T("R1", "01", "T0300", "24.19", "P1", "1000000000001"),
            T("P2", "02", "T0003", "-30.00", estado: "P"), T("R2", "02", "T0300", "30.00", "P2", "1000000000002", estado: "P"),
            T("P3", "03", "T0003", "-15.00"), T("R3", "03", "T0300", "15.00", "P3", "1000000000003"), T("F3", "20", "T0805", "8.00", "P3", moneda: "USD"));
        var (nuevas, pendientes) = ServicioExtractoPayPal.Seleccionar(movs, new DateTime(2026, 1, 1));
        Assert.Equal(["P1", "P3", "R1", "R3"], nuevas.Select(m => m.IdTransaccion).Order());
        Assert.Equal(3, pendientes.Count);
        Assert.Contains(pendientes, p => p.Contains("USD"));

        // Lo que ya tiene línea no vuelve a entrar.
        var conLinea = movs.Select(m => m.IdTransaccion is "P1" or "R1" ? m with { IdLineaExtracto = 7 } : m).ToList();
        Assert.Equal(["P3", "R3"], ServicioExtractoPayPal.Seleccionar(conLinea, new DateTime(2026, 1, 1)).Nuevas.Select(m => m.IdTransaccion).Order());
        Assert.Equal(("D", "H"), (ServicioExtractoPayPal.Sentido(movs[0]), ServicioExtractoPayPal.Sentido(movs[1])));
    }

    [Fact]
    public void La_parte_pagada_con_saldo_se_compensa_con_los_socios_una_sola_vez_y_solo_con_todo_el_pago_en_el_extracto()
    {
        var movs = Leer(
            // Pagado con banco en parte (15,89 de 20,57): 4,68 de saldo de los socios.
            T("P2", "05", "T0006", "-20.57"), T("R2", "05", "T0300", "15.89", "P2", "1000000000002"),
            // Pagado con banco en parte, devuelto entero y retirado lo que vino del banco: lo que se queda en el saldo es justo lo que puso; nada.
            T("P8", "06", "T0003", "-1162.00"), T("R8", "06", "T0300", "1135.03", "P8", "1000000000008"),
            T("D8", "10", "T1107", "1162.00", "P8"), T("W8", "12", "T0403", "-1135.03", "P8", "YYW0000000000008"),
            // Pagado entero con banco: nada.
            T("P1", "01", "T0003", "-24.19"), T("R1", "01", "T0300", "24.19", "P1", "1000000000001"),
            // Devuelto y aún sin retirar al banco… pero la devolución está pendiente en PayPal: espera.
            T("P9", "07", "T0003", "-10.00"), T("R9", "07", "T0300", "10.00", "P9", "1000000000009"), T("D9", "08", "T1107", "10.00", "P9", estado: "P"),
            // Particular con parte de saldo: no va al extracto ni se compensa.
            T("P4", "07", "T0003", "-12.00"), T("K4", "07", "T0700", "5.00", "P4"));
        var (nuevas, _) = ServicioExtractoPayPal.Seleccionar(movs, new DateTime(2026, 1, 1));
        var c = Assert.Single(ServicioExtractoPayPal.Compensaciones(movs, nuevas, new Dictionary<string, decimal>()));
        Assert.Equal(("P2", new DateTime(2026, 2, 5), 4.68m), (c.IdPago, c.Fecha, c.Importe));
        Assert.Equal("PAYPAL Pagado con saldo de los socios · Comercio Ficticio SL · pago P2", ServicioExtractoPayPal.ConceptoCompensacion(c));

        // Ya compensado: nada. Con todo ya en el extracto (líneas puestas), tampoco.
        Assert.Empty(ServicioExtractoPayPal.Compensaciones(movs, nuevas, new Dictionary<string, decimal> { ["P2"] = 4.68m }));
        var enExtracto = movs.Select(m => nuevas.Contains(m) ? m with { IdLineaExtracto = 1 } : m).ToList();
        Assert.Empty(ServicioExtractoPayPal.Compensaciones(enExtracto, [], new Dictionary<string, decimal> { ["P2"] = 4.68m }));

        // Si la devolución de P9 se completa y se queda en el saldo, vuelve a los socios: cargo de 10.
        var completada = movs.Select(m => m.IdTransaccion == "D9" ? m with { Estado = "S" } : m).ToList();
        var (nuevas2, _) = ServicioExtractoPayPal.Seleccionar(completada, new DateTime(2026, 1, 1));
        var c9 = ServicioExtractoPayPal.Compensaciones(completada, nuevas2, new Dictionary<string, decimal> { ["P2"] = 4.68m }).Single();
        Assert.Equal(("P9", -10m), (c9.IdPago, c9.Importe));
    }

    [Fact]
    public void El_mandato_es_la_palabra_con_letras_y_cifras_justo_antes_de_la_referencia()
    {
        Assert.Equal("5VE22254269KL", ServicioReasignacionPayPal.Mandato("RECIBO PAYPAL EUROPE 5VE22254269KL 1053565419136/PAYPAL", "1053565419136"));
        Assert.Equal("5VE22254269KL", ServicioReasignacionPayPal.Mandato("recibo paypal 5ve22254269kl 1053565419136", "1053565419136"));
        Assert.Null(ServicioReasignacionPayPal.Mandato("RECIBO PAYPAL EUROPE 1053565419136/PAYPAL", "1053565419136"));
        Assert.Null(ServicioReasignacionPayPal.Mandato("RECIBO PAYPAL 5VE22254269KL", "1053565419136"));
        Assert.Null(ServicioReasignacionPayPal.Mandato("RECIBO PAYPALEUROPESARL 1053565419136", "1053565419136"));
    }

    [Fact]
    public void Las_lineas_del_banco_se_cruzan_por_referencia_y_si_no_la_traen_por_importe_y_fecha()
    {
        var movs = Leer(
            T("R1", "02", "T0300", "24.19", "P1", "1000000000001"), T("R2", "05", "T0300", "13.99", "P2", "1000000000002"),
            T("R3", "06", "T0300", "13.99", "P3", "1000000000003"), T("R4", "01", "T0300", "50.00", "P4", "1000000000004"),
            T("W5", "10", "T0403", "-30.00", "D5", "YYW0000000000005"));
        var lineas = new List<(int, DateTime, string, decimal, string)>
        {
            (1, new DateTime(2026, 2, 3), "D", 24.19m, "RECIBO PAYPAL 5VE22254269KL 1000000000001/PAYPAL"),
            (2, new DateTime(2026, 2, 9), "D", 13.99m, "RECIBO PayPal Europe MANDATO 5VE22254269KL, DE"),
            (3, new DateTime(2026, 2, 9), "D", 13.99m, "RECIBO PayPal Europe MANDATO 5VE22254269KL, DE"),
            (4, new DateTime(2026, 2, 20), "D", 50.00m, "RECIBO PayPal Europe MANDATO 5VE22254269KL, DE"),
            (5, new DateTime(2026, 2, 11), "H", 30.00m, "PPLXLU02.PAYPAL YYW0000000000005"),
            (6, new DateTime(2026, 2, 11), "H", 24.19m, "ABONO PAYPAL SIN REFERENCIA"),
        };
        var r = ServicioReasignacionPayPal.Cruzar(lineas, movs);
        Assert.Equal(("R1", false), (r[1].Mov.IdTransaccion, r[1].PorImporte));
        // Dos cargos iguales sin referencia toman dos recargas distintas, la más cercana primero.
        Assert.Equal(["R2", "R3"], new[] { r[2].Mov.IdTransaccion, r[3].Mov.IdTransaccion }.Order());
        Assert.True(r[2].PorImporte && r[3].PorImporte);
        // A más de 10 días no se cruza; un abono sin referencia, tampoco.
        Assert.False(r.ContainsKey(4));
        Assert.Equal("W5", r[5].Mov.IdTransaccion);
        Assert.False(r.ContainsKey(6));
    }

    [Fact]
    public void El_reparto_entre_varias_cuentas_suma_el_importe_exacto()
    {
        Assert.Equal([33.33m, 66.67m], ServicioReasignacionPayPal.Repartir(100m, [1m, 2m]));
        Assert.Equal([20.57m], ServicioReasignacionPayPal.Repartir(20.57m, [15.89m]));
        var partes = ServicioReasignacionPayPal.Repartir(10m, [1m, 1m, 1m]);
        Assert.Equal(10m, partes.Sum());
        Assert.Equal([5m, 0m], ServicioReasignacionPayPal.Repartir(5m, [0m, 0m]));
    }

    [Fact]
    public void La_factura_que_encaja_es_la_del_mismo_importe_cercana_y_mejor_si_el_proveedor_es_el_comercio()
    {
        var pago = Leer(T("P1", "10", "T0003", "-20.57", nombre: "IONOS Cloud S.L.U.")).Single();
        FacturaPayPal F(int id, int dia, decimal importe, string proveedor) => new(id, $"F-{id}", new DateTime(2026, 2, dia), importe, proveedor, false);
        var elegida = PagosConSaldoPayPal.Elegir(pago, [F(1, 9, 20.57m, "Otro proveedor SA"), F(2, 1, 20.57m, "Ionos Cloud SLU"), F(3, 10, 20.60m, "IONOS Cloud")]);
        Assert.Equal((2, true), (elegida!.IdRegistro, elegida.MismoNombre));
        Assert.Equal(1, PagosConSaldoPayPal.Elegir(pago, [F(1, 9, 20.58m, "Otro proveedor SA")])!.IdRegistro);
        Assert.Null(PagosConSaldoPayPal.Elegir(pago, [F(1, 9, 20.60m, "IONOS"), new FacturaPayPal(2, "F-2", new DateTime(2025, 12, 1), 20.57m, "IONOS", false)]));

        var aviso = new PagoConSaldoPayPal("P1", new DateTime(2026, 2, 10), "IONOS Cloud S.L.U.", 20.57m, elegida).Aviso;
        Assert.Equal("Pagado con saldo de PayPal el 10/02/2026 a IONOS Cloud S.L.U., 20,57 €: no hay cargo en el banco (factura F-2 del 01/02/2026 · Ionos Cloud SLU).", aviso);
    }
}
