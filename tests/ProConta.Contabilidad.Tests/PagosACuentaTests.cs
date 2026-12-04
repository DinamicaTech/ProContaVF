using ProConta.Contabilidad.Dividendos;

namespace ProConta.Contabilidad.Tests;

/// <summary>
/// Pagos a cuenta en el reparto de dividendos, sin BD (contabilidad/procesos/aplicacion-resultado 2026-12-04 10:05): «Ajustar a la participación»,
/// lo pendiente de pagar, el anticipo de la 551, la imputación FIFO de los pagos y el texto del acta. Datos inventados.
/// </summary>
[Trait("Area", "Contabilidad")]
public sealed class PagosACuentaTests
{
    private static readonly DateTime Fecha = new(2026, 12, 15);

    [Fact]
    public void Ajustar_a_la_participacion_con_30000_y_22000_pagados_al_50_por_ciento()
    {
        var netos = CalculoDividendos.AjustarAParticipacion([30000m, 22000m], [50m, 50m]);
        Assert.Equal([30000m, 30000m], netos);

        var p = CalculoDividendos.Calcular(Fecha, ConfiguracionDividendos.Defecto,
        [
            new(1, "Socia Uno", 50m, "5260001", "4751011", netos[0], 30000m),
            new(2, "Socio Dos", 50m, "5260002", "4751012", netos[1], 22000m),
        ]);
        Assert.All(p.Socios, s => { Assert.Equal(37037.04m, s.Bruto); Assert.Equal(7037.04m, s.Retencion); });
        Assert.Equal((30000m, 0m), (p.Socios[0].PagadoACuenta, p.Socios[0].Pendiente));
        Assert.Equal((22000m, 8000m), (p.Socios[1].PagadoACuenta, p.Socios[1].Pendiente));
        Assert.Equal(88148.16m, p.TotalDebe);
        Assert.Equal(p.TotalDebe, p.TotalHaber);
        // Un asiento por socio: cada uno saca su bruto de la cuenta de reservas.
        Assert.Equal([37037.04m, 37037.04m], p.Asientos.Select(x => x.Lineas[0].Debe));
        Assert.Equal(74074.08m, p.Lineas.Where(l => l.Cuenta == "1130000").Sum(l => l.Debe));
        Assert.Contains(p.Avisos, a => a.Contains("Socio Dos") && a.Contains("8.000,00") && a.Contains("Pago de dividendos"));
    }

    [Fact]
    public void Ajustar_reparte_por_el_peso_entre_los_marcados_y_nadie_cobra_menos_de_lo_pagado()
    {
        // Un solo socio marcado: cobra lo suyo, no el doble.
        Assert.Equal([30000m], CalculoDividendos.AjustarAParticipacion([30000m], [50m]));
        // Tercios: el reparto al céntimo nunca deja a nadie por debajo de lo pagado.
        var netos = CalculoDividendos.AjustarAParticipacion([1000m, 0m, 500m], [33.3333m, 33.3333m, 33.3334m]);
        Assert.True(netos[0] >= 1000m && netos[2] >= 500m);
        Assert.True(CalculoDividendos.GuardaLaParticipacion(netos, [33.3333m, 33.3333m, 33.3334m]));
        // Sin pagos, nada que proponer.
        Assert.Equal([0m, 0m], CalculoDividendos.AjustarAParticipacion([0m, 0m], [50m, 50m]));
        Assert.False(CalculoDividendos.GuardaLaParticipacion([30000m, 22000m], [50m, 50m]));
    }

    [Fact]
    public void Pagado_mayor_que_el_neto_avisa_y_solo_imputa_el_neto()
    {
        var p = CalculoDividendos.Calcular(Fecha, ConfiguracionDividendos.Defecto, [new(1, "Socia Uno", 100m, "5260001", "4751011", 1000m, 1500m)]);
        Assert.Equal(1000m, p.Socios[0].PagadoACuenta);
        Assert.Equal(0m, p.Socios[0].Pendiente);
        Assert.Contains(p.Avisos, a => a.Contains("exceso de 500,00"));
    }

    [Fact]
    public void El_anticipo_de_la_551_entra_en_el_asiento_y_cuenta_como_pagado()
    {
        var p = CalculoDividendos.Calcular(Fecha, ConfiguracionDividendos.Defecto,
            [new(1, "Socia Uno", 100m, "5260001", "4751011", 6000m, 6000m)], anticipo: new AnticipoDividendos("5510001", 1, 6000m));
        Assert.Contains(new LineaDividendos("5260001", 6000m, 0m, "Imputación del anticipo de la 5510001 Socia Uno"), p.Lineas);
        Assert.Contains(new LineaDividendos("5510001", 0m, 6000m, "Imputación del anticipo de la 5510001 Socia Uno"), p.Lineas);
        Assert.Equal(6000m, p.Socios[0].AnticipoImputado);
        Assert.Equal(p.TotalDebe, p.TotalHaber);
        Assert.Equal(0m, p.Pendiente);
        // El saldo de la 526 del socio queda a cero: −bruto + retención + anticipo = −neto + anticipo.
        Assert.Equal(0m, p.Lineas.Where(l => l.Cuenta == "5260001").Sum(l => l.Debe - l.Haber));
    }

    [Fact]
    public void El_anticipo_por_participacion_reparte_49113_81_al_50_por_ciento_con_el_resto_mayor()
    {
        var anticipo = new AnticipoDividendos("5510001", null, 49113.81m);
        Assert.True(anticipo.PorParticipacion);
        var partes = CalculoDividendos.PartesAnticipo(anticipo, [(1, 50m), (2, 50m)]);
        Assert.Equal(24556.91m, partes[1]);
        Assert.Equal(24556.90m, partes[2]);
        // Un socio elegido lo lleva entero; si no está en el reparto, nadie.
        Assert.Equal(49113.81m, CalculoDividendos.PartesAnticipo(anticipo with { IdSocio = 2 }, [(1, 50m), (2, 50m)])[2]);
        Assert.Empty(CalculoDividendos.PartesAnticipo(anticipo with { IdSocio = 3 }, [(1, 50m), (2, 50m)]));

        // «Ajustar a la participación» con lo pagado = la parte del anticipo: neto = pagado, sin 0,01 pendiente.
        var netos = CalculoDividendos.AjustarAParticipacion([partes[1], partes[2]], [50m, 50m]);
        Assert.Equal([24556.91m, 24556.90m], netos);
        var p = CalculoDividendos.Calcular(Fecha, ConfiguracionDividendos.Defecto,
        [
            new(1, "Socia Uno", 50m, "5260001", "4751011", netos[0], partes[1]),
            new(2, "Socio Dos", 50m, "5260002", "4751012", netos[1], partes[2]),
        ], anticipo: anticipo);
        Assert.Equal(0m, p.Pendiente);
        Assert.Equal(49113.81m, p.PagadoACuenta);
        Assert.Equal([24556.91m, 24556.90m], p.Socios.Select(s => s.AnticipoImputado));
        Assert.Contains(new LineaDividendos("5260001", 24556.91m, 0m, "Imputación del anticipo de la 5510001 Socia Uno"), p.Lineas);
        Assert.Contains(new LineaDividendos("5260002", 24556.90m, 0m, "Imputación del anticipo de la 5510001 Socio Dos"), p.Lineas);
        // Un asiento por socio (2026-12-04 18:10): cada uno lleva su parte del anticipo a la 551 y cuadra solo.
        Assert.Equal(2, p.Asientos.Count);
        Assert.Contains(new LineaDividendos("5510001", 0m, 24556.91m, "Imputación del anticipo de la 5510001 Socia Uno"), p.Asientos[0].Lineas);
        Assert.Contains(new LineaDividendos("5510001", 0m, 24556.90m, "Imputación del anticipo de la 5510001 Socio Dos"), p.Asientos[1].Lineas);
        Assert.DoesNotContain(p.Asientos[0].Lineas, l => l.Cuenta == "5260002");
        Assert.All(p.Asientos, a => Assert.Equal(a.TotalDebe, a.TotalHaber));
        Assert.Equal(49113.81m, p.Lineas.Where(l => l.Cuenta == "5510001").Sum(l => l.Haber));
        Assert.Equal(p.TotalDebe, p.TotalHaber);
        // La 526 de cada socio queda a cero: −bruto + retención + su parte = −neto + su parte.
        Assert.Equal(0m, p.Lineas.Where(l => l.Cuenta == "5260001").Sum(l => l.Debe - l.Haber));
        Assert.Equal(0m, p.Lineas.Where(l => l.Cuenta == "5260002").Sum(l => l.Debe - l.Haber));
    }

    [Fact]
    public void Ajustar_tolera_un_centimo_por_socio_y_propone_neto_igual_a_pagado()
    {
        Assert.Equal([24556.90m, 24556.91m], CalculoDividendos.AjustarAParticipacion([24556.90m, 24556.91m], [50m, 50m]));
        Assert.Equal([100.00m, 100.01m, 100.00m], CalculoDividendos.AjustarAParticipacion([100.00m, 100.01m, 100.00m], [33.3333m, 33.3333m, 33.3334m]));
        // Margen de un céntimo sobre la parte proporcional del total pagado: 100,00 + 100,02 (partes 100,01 y 100,01) se acepta;
        // 100,00 + 100,03 (partes 100,02 y 100,01) ya no, y se ajusta al mayor.
        Assert.Equal([100.00m, 100.02m], CalculoDividendos.AjustarAParticipacion([100.00m, 100.02m], [50m, 50m]));
        Assert.Equal([100.03m, 100.03m], CalculoDividendos.AjustarAParticipacion([100.00m, 100.03m], [50m, 50m]));
    }

    [Fact]
    public void Imputacion_fifo_de_los_pagos_de_un_socio()
    {
        MovimientoDividendos M(int id, int mes, decimal importe, string texto, bool apertura = false) => new(id, new DateTime(2026, mes, 1), importe, texto, apertura);
        var pagos = CalculoPagosACuenta.Imputar(1, "Socia Uno", "5260001",
        [
            M(5, 6, 4000m, "Transferencia junio"),
            M(1, 1, 3000m, "Asiento de apertura", apertura: true),
            M(3, 3, 5000m, "Transferencia marzo"),
            M(4, 4, -6000m, "Reparto 1 del 01/04/2026"),
        ]);
        Assert.Equal(3, pagos.Count);
        Assert.Equal(("Saldo de apertura", 3000m, 0m), (pagos[0].Concepto, pagos[0].Importe, pagos[0].Pendiente));
        Assert.Equal(("Transferencia marzo", 2000m), (pagos[1].Concepto, pagos[1].Pendiente));
        Assert.True(pagos[1].Parcial);
        Assert.Equal(["Reparto 1 del 01/04/2026"], pagos[1].CubiertoPor);
        Assert.Equal((4000m, false), (pagos[2].Pendiente, pagos[2].Imputado));
        Assert.Equal(6000m, pagos.Sum(p => p.Pendiente)); // = saldo deudor de la 526
    }

    [Fact]
    public void Lo_que_un_reparto_deja_pendiente_cubre_los_pagos_posteriores()
    {
        var pagos = CalculoPagosACuenta.Imputar(2, "Socio Dos", "5260002",
        [
            new(1, new DateTime(2026, 3, 1), -8000m, "Reparto 2 del 01/03/2026"),
            new(2, new DateTime(2026, 3, 10), 8000m, "Pago de dividendos Socio Dos"),
            new(3, new DateTime(2026, 5, 10), 1500m, "Pago a cuenta mayo"),
        ]);
        Assert.True(pagos[0].Imputado);
        Assert.Equal(["Reparto 2 del 01/03/2026"], pagos[0].CubiertoPor);
        Assert.Equal(1500m, pagos[1].Pendiente);
    }

    [Fact]
    public void El_acta_recoge_los_pagos_a_cuenta_y_lo_pendiente_y_sin_ellos_no_cambia()
    {
        SocioActa S(string n, decimal percibido, decimal pendiente) => new(n, 1000, "Del 1 al 1.000", 50m, 37037.04m, 7037.04m, 30000m, null, percibido, pendiente);
        var con = new DatosActa(1, "Empresa de Pruebas, S.L.", "B00000000", 10m, Fecha, "11:00", "reservas voluntarias", 19m,
            [S("Socia Uno", 30000m, 0m), S("Socio Dos", 22000m, 8000m)], null, "Socia Uno", "Socio Dos", []);
        var html = ActaDividendos.Html(con);
        Assert.Contains("Los socios han percibido con anterioridad, a cuenta de este dividendo, 52.000,00 euros netos", html);
        Assert.Contains("El importe pendiente de pago, 8.000,00 euros netos, se abonará a los socios según la columna «Pendiente de pago».", html);
        Assert.Contains("<th>Percibido a cuenta</th><th>Pendiente de pago</th>", html);

        var sin = ActaDividendos.Html(con with { Socios = [S("Socia Uno", 0m, 30000m), S("Socio Dos", 0m, 30000m)] });
        Assert.DoesNotContain("Percibido a cuenta", sin);
        Assert.DoesNotContain("percibido con anterioridad", sin);
    }

    [Fact]
    public void Dos_repartos_el_mismo_dia_llevan_su_numero_en_el_nombre_del_acta()
    {
        Assert.Equal("ActaDividendosEmpresa20261215.pdf", ActaDividendos.NombreFichero("Empresa de Pruebas, S.L.", Fecha));
        Assert.Equal("ActaDividendosEmpresa20261215-7.pdf", ActaDividendos.NombreFichero("Empresa de Pruebas, S.L.", Fecha, 7));
    }
}
