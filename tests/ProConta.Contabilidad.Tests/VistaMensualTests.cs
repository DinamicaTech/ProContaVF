using ProConta.Contabilidad.Mayor;

namespace ProConta.Contabilidad.Tests;

/// <summary>Vista «Mensual» del Mayor (contabilidad/mayor/vista-mensual): meses, estados, movimientos sin mes y cuadre con el saldo.</summary>
[Trait("Area", "Contabilidad")]
public sealed class VistaMensualTests
{
    private static readonly IReadOnlyList<EjercicioMayor> Ejercicios = [new(1, 2025, false), new(2, 2026, false)];
    private readonly List<ApunteMayor> _apuntes = [];
    private readonly Dictionary<int, InfoApunteMensual> _info = [];
    private readonly string _cuenta;
    private int _id;

    public VistaMensualTests() : this("4300012") { }
    private VistaMensualTests(string cuenta) => _cuenta = cuenta;

    private static DateTime D(int a, int m, int d) => new(a, m, d);

    private ApunteMayor Apunte(DateTime fecha, decimal debe, decimal haber, string concepto, string? documento, bool banco, DateTime? fechaFactura = null, byte tipo = 0, string? cuenta = null)
    {
        _id++;
        var a = new ApunteMayor(_id, 1000 + _id, 1, fecha.Year == 2025 ? 1 : 2, fecha.Year, fecha, tipo, cuenta ?? _cuenta, debe, haber, concepto, documento, null, fechaFactura, null, null);
        _apuntes.Add(a);
        _info[_id] = new InfoApunteMensual(banco, fechaFactura);
        return a;
    }

    private void Factura(DateTime fecha, decimal importe, string numero, DateTime? contable = null) =>
        Apunte(contable ?? fecha, importe, 0m, $"Fra. {numero}", numero, banco: false, fechaFactura: fecha);
    private void Cobro(DateTime fecha, decimal importe, string? numero) => Apunte(fecha, 0m, importe, "Ingreso en BANCO SINTÉTICO", numero, banco: true);
    private void Devolucion(DateTime fecha, decimal importe, string? numero) => Apunte(fecha, importe, 0m, "Recibo devuelto BANCO SINTÉTICO", numero, banco: true);

    private ResultadoMensual Calcular(bool plataforma = false) =>
        CalculadoraMensual.Calcular(new DatosMayor(_apuntes, [], new Dictionary<string, string>()), Ejercicios, _info, plataforma);

    /// <summary>Invariante: pendiente por meses + sin mes = saldo de la subcuenta (sin las aperturas que continúan).</summary>
    private void ComprobarCuadre(ResultadoMensual r, bool cliente = true)
    {
        var saldo = _apuntes.Where(a => !(a.EsApertura && a.Ejercicio == 2026)).Sum(a => cliente ? a.Debe - a.Haber : a.Haber - a.Debe);
        Assert.Equal(saldo, r.Saldo);
        Assert.Equal(r.Meses.Sum(m => m.Movimientos.Count) + r.SinMes.Count, _apuntes.Count(a => !(a.EsApertura && a.Ejercicio == 2026)));
    }

    [Fact]
    public void Cada_movimiento_va_al_mes_de_su_factura_y_no_al_del_cobro()
    {
        Factura(D(2025, 1, 3), 950m, "82601");
        Cobro(D(2025, 1, 5), 950m, "82601");
        Factura(D(2025, 10, 3), 950m, "82826");
        Cobro(D(2025, 10, 6), 950m, "82826");
        Devolucion(D(2025, 10, 9), 950m, "82826");
        Cobro(D(2025, 11, 30), 950m, "F82826");                       // con «F»: es la misma factura

        var r = Calcular();

        Assert.True(r.Aplicable);
        Assert.True(r.EsCliente);
        Assert.Equal([D(2025, 1, 1), D(2025, 10, 1)], r.Meses.Select(m => m.Mes));
        var octubre = r.Meses[1];
        Assert.Equal(EstadoMes.AlDia, octubre.Estado);
        Assert.Equal(950m, octubre.Facturado);
        Assert.Equal(950m, octubre.Cobrado);                          // 1.900 cobrados − 950 devueltos
        Assert.Equal(1, octubre.Devoluciones);
        Assert.Equal(D(2025, 11, 30), octubre.UltimoCobro);
        Assert.Equal(58, octubre.DiasUltimoCobro);
        Assert.Equal(4, octubre.Movimientos.Count);
        Assert.Empty(r.SinMes);
        ComprobarCuadre(r);
    }

    [Fact]
    public void El_mes_es_el_de_la_fecha_de_la_factura_aunque_se_contabilice_despues()
    {
        Factura(D(2026, 1, 3), 1160m, "83008", contable: D(2026, 3, 31));
        Cobro(D(2026, 1, 5), 1160m, "83008");

        var r = Calcular();

        Assert.Equal(D(2026, 1, 1), Assert.Single(r.Meses).Mes);
        Assert.Equal(EstadoMes.AlDia, r.Meses[0].Estado);
    }

    [Fact]
    public void Una_factura_cuyo_asiento_esta_enlazado_con_el_banco_sigue_siendo_la_factura_de_su_mes()
    {
        Cobro(D(2026, 9, 3), 780m, "83212");
        Apunte(D(2026, 9, 8), 778m, 0m, "Venta a INQUILINO SINTÉTICO", "83212", banco: true, fechaFactura: D(2026, 9, 8));

        var r = Calcular();

        var septiembre = Assert.Single(r.Meses);
        Assert.Equal(D(2026, 9, 1), septiembre.Mes);
        Assert.Equal(778m, septiembre.Facturado);
        Assert.Equal(780m, septiembre.Cobrado);
        Assert.Equal(0, septiembre.Devoluciones);
        Assert.Equal(EstadoMes.DeMas, septiembre.Estado);
        Assert.Empty(r.SinMes);
        ComprobarCuadre(r);
    }

    [Fact]
    public void Estados_pendiente_parcial_y_de_mas_y_el_mes_cuenta_desde_que_se_emite_la_factura()
    {
        Factura(D(2026, 1, 3), 950m, "A1");
        Cobro(D(2026, 1, 5), 950m, "A1");
        Devolucion(D(2026, 1, 8), 950m, "A1");
        Cobro(D(2026, 2, 13), 973m, "A1");                            // con gastos de devolución
        Factura(D(2026, 4, 3), 950m, "A4");
        Cobro(D(2026, 4, 28), 500m, "A4");
        Factura(D(2026, 7, 3), 975m, "A7");
        Cobro(D(2026, 7, 4), 975m, "A7");
        Devolucion(D(2026, 7, 8), 975m, "A7");
        Factura(D(2026, 12, 3), 975m, "A12");                         // el mes en curso también es pendiente

        var r = Calcular();

        Assert.Equal([EstadoMes.DeMas, EstadoMes.Parcial, EstadoMes.Pendiente, EstadoMes.Pendiente], r.Meses.Select(m => m.Estado));
        Assert.Equal([-23m, 450m, 975m, 975m], r.Meses.Select(m => m.Pendiente));
        Assert.Null(r.Meses[2].UltimoCobro);                          // todo lo cobrado se devolvió
        Assert.Equal([D(2026, 4, 1), D(2026, 7, 1), D(2026, 12, 1)], r.PorReclamar.Select(m => m.Mes));
        ComprobarCuadre(r);

        var texto = r.TextoReclamar("INQUILINO SINTÉTICO", D(2026, 12, 10));
        Assert.Contains("Recibos pendientes de INQUILINO SINTÉTICO a 10/12/2026:", texto);
        Assert.Contains("- Abril 2026: 450,00 € (de 950,00 €) · factura A4", texto);
        Assert.Contains("- Julio 2026: 975,00 € · factura A7", texto);
        Assert.Contains("Total: 2.400,00 €", texto);
        Assert.Equal("", r.TextoReclamar("X", D(2026, 12, 10), soloMes: D(2026, 1, 1)));
    }

    [Fact]
    public void Lo_que_no_se_sabe_de_que_mes_es_va_aparte_con_su_motivo_y_como_mucho_una_propuesta()
    {
        Apunte(D(2025, 1, 1), 1900m, 0m, "ASIENTO DE APERTURA", null, banco: false, tipo: TiposAsientoMayor.Apertura);
        Apunte(D(2026, 1, 1), 2850m, 0m, "ASIENTO DE APERTURA", null, banco: false, tipo: TiposAsientoMayor.Apertura);   // continúa 2025: no cuenta
        Factura(D(2025, 7, 3), 950m, "82751");
        Cobro(D(2025, 7, 4), 950m, "82751");
        Devolucion(D(2025, 7, 8), 950m, "82751");
        Cobro(D(2025, 8, 19), 950m, null);                            // mismo importe que el pendiente de julio: se propone
        Cobro(D(2025, 9, 2), 300m, "0000000000");                     // sin número y sin mes con ese pendiente
        Cobro(D(2025, 9, 5), 950m, "99999");                          // número que no es de la subcuenta
        Apunte(D(2025, 12, 31), 0m, 50m, "Regularización de saldo", null, banco: false);

        var r = Calcular();

        Assert.Single(r.Meses);
        Assert.Equal(EstadoMes.Pendiente, r.Meses[0].Estado);
        Assert.Equal(5, r.SinMes.Count);
        var apertura = r.SinMes[0];
        Assert.Equal(TipoMovimientoMes.Apertura, apertura.Tipo);
        Assert.Contains("Añade 2024", apertura.Motivo);
        var propuesto = r.SinMes[1];
        Assert.Equal(D(2025, 7, 1), propuesto.MesPropuesto);
        Assert.Equal("82751", propuesto.NumeroPropuesto);
        Assert.Contains("Mismo importe que el pendiente de julio 2025", propuesto.Motivo);
        Assert.Null(r.SinMes[2].MesPropuesto);
        Assert.Equal("Sin número de factura.", r.SinMes[2].Motivo);
        Assert.Contains("El número 99999 no es de ninguna factura", r.SinMes[3].Motivo);
        Assert.Equal(D(2025, 7, 1), r.SinMes[3].MesPropuesto);        // también cuadra con julio: es solo una propuesta, decide el operador
        Assert.Equal(TipoMovimientoMes.Ajuste, r.SinMes[4].Tipo);
        Assert.Contains("No es una factura ni un movimiento del banco", r.SinMes[4].Motivo);
        ComprobarCuadre(r);
    }

    [Fact]
    public void Sin_factura_solo_se_senala_en_subcuentas_regulares()
    {
        foreach (var m in new[] { 1, 2, 3, 4, 5, 6, 7, 9, 10, 11, 12 })   // falta agosto
        {
            Factura(D(2026, m, 1), 84.70m, $"TE-{m:00}");
            Cobro(D(2026, m, 19), 84.70m, $"TE-{m:00}");
        }
        var regular = Calcular();
        Assert.Equal(12, regular.Meses.Count);
        Assert.Equal(EstadoMes.SinFactura, regular.Meses[7].Estado);
        Assert.Equal(D(2026, 8, 1), regular.Meses[7].Mes);
        Assert.True(regular.Meses[7].EsIncidencia);
        Assert.False(regular.Meses[7].PorReclamar);

        _apuntes.RemoveAll(a => a.Fecha.Month is 2 or 4 or 6);          // 8 de 12: esporádica
        var esporadica = Calcular();
        Assert.DoesNotContain(esporadica.Meses, m => m.Estado == EstadoMes.SinFactura);
        Assert.Equal(8, esporadica.Meses.Count);
    }

    [Fact]
    public void Varias_facturas_en_el_mes_se_suman_y_una_rectificativa_va_a_su_mes()
    {
        Factura(D(2026, 6, 1), 84.70m, "TE-06114");
        Factura(D(2026, 6, 12), 39m, "TE-06377");
        Cobro(D(2026, 6, 19), 84.70m, "TE-06114");
        Apunte(D(2026, 7, 2), 0m, 39m, "Abono TE-R1", "TE-R1", banco: false, fechaFactura: D(2026, 7, 2));

        var r = Calcular();

        Assert.Equal(2, r.Meses.Count);
        Assert.Equal(["TE-06114", "TE-06377"], r.Meses[0].Facturas);
        Assert.Equal(123.70m, r.Meses[0].Facturado);
        Assert.Equal(EstadoMes.Parcial, r.Meses[0].Estado);
        Assert.Equal(-39m, r.Meses[1].Facturado);
        Assert.Empty(r.SinMes);
        ComprobarCuadre(r);
    }

    [Fact]
    public void En_proveedores_la_factura_va_al_haber_y_el_pago_al_debe()
    {
        var p = new VistaMensualTests("4100023");
        p.Apunte(D(2026, 5, 1), 0m, 84.70m, "Fra. TE-05", "TE-05", banco: false, fechaFactura: D(2026, 5, 1));
        p.Apunte(D(2026, 5, 19), 84.70m, 0m, "Pago desde BANCO SINTÉTICO", "TE-05", banco: true);
        p.Apunte(D(2026, 11, 1), 0m, 84.70m, "Fra. TE-11", "TE-11", banco: false, fechaFactura: D(2026, 11, 1));

        var r = p.Calcular();

        Assert.False(r.EsCliente);
        Assert.Equal([EstadoMes.AlDia, EstadoMes.Pendiente], r.Meses.Select(m => m.Estado));
        Assert.Equal(TipoMovimientoMes.Cobro, r.Meses[0].Movimientos[1].Tipo);
        Assert.StartsWith("Facturas pendientes de pago a PROVEEDOR", r.TextoReclamar("PROVEEDOR", D(2026, 12, 10)));
        p.ComprobarCuadre(r, cliente: false);
    }

    [Fact]
    public void Sin_la_informacion_del_banco_se_deduce_del_concepto_y_de_la_fecha_del_libro_de_IVA()
    {
        Factura(D(2026, 3, 2), 500m, "M1");
        Cobro(D(2026, 3, 9), 500m, "M1");
        var r = CalculadoraMensual.Calcular(new DatosMayor(_apuntes, [], new Dictionary<string, string>()), Ejercicios);
        Assert.Equal(EstadoMes.AlDia, Assert.Single(r.Meses).Estado);
        Assert.Equal(TipoMovimientoMes.Cobro, r.Meses[0].Movimientos[1].Tipo);
    }

    [Fact]
    public void No_se_aplica_a_varias_subcuentas_a_otras_cuentas_ni_a_las_plataformas_y_dice_que_hacer()
    {
        Factura(D(2026, 1, 3), 950m, "A1");
        var plataforma = Calcular(plataforma: true);
        Assert.False(plataforma.Aplicable);
        Assert.Equal(CalculadoraMensual.PorQuePlataforma, plataforma.PorQueNo);

        Apunte(D(2026, 1, 3), 10m, 0m, "Otra", null, banco: false, cuenta: "4300099");
        var varias = Calcular();
        Assert.False(varias.Aplicable);
        Assert.Equal(CalculadoraMensual.PorQueUnaSubcuenta, varias.PorQueNo);

        var banco = new VistaMensualTests("5720001");
        banco.Apunte(D(2026, 1, 3), 10m, 0m, "Ingreso", null, banco: true);
        Assert.False(banco.Calcular().Aplicable);
        Assert.False(CalculadoraMensual.Calcular(DatosMayor.Vacio, Ejercicios).Aplicable);
    }
}
