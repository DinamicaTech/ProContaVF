using ProConta.Contabilidad.Diario;
using ProConta.Contabilidad.Mayor;
using ProConta.Contabilidad.UI.Asientos;
using ProConta.Contabilidad.UI.Diario;

namespace ProConta.Contabilidad.UI.Tests;

/// <summary>La vista común del asiento, «Debe y Haber enfrentados» (contabilidad/pantalla-de-asientos 2026-12-05 09:28 y 09:34).</summary>
[Trait("Area", "Contabilidad")]
public class VistaAsientoVMTests
{
    private static readonly EjercicioDiario Ej = new(9001, 2026, false, null);

    private static ApunteDiario Ap(int orden, string cuenta, decimal debe, decimal haber, string? concepto = null) =>
        new() { IdApunte = orden, Orden = orden, Cuenta = cuenta, NombreCuenta = "Cuenta " + cuenta, Debe = debe, Haber = haber, ConceptoPropio = concepto };

    [Fact]
    public void Reparte_los_apuntes_por_lado_con_su_concepto_y_cuadra()
    {
        var a = new AsientoDiario
        {
            IdAsiento = 13188, Ejercicio = Ej, Fecha = new DateTime(2026, 11, 27), Descripcion = "Suministros sintéticos · F-1", EsAutomatico = true,
            MotorPropietario = "compras/factura-compra", CodigoProceso = "CONTABILIZAR_FACTURA", ClaveEjecucion = "9.1", GrabadoEl = new DateTime(2026, 12, 4, 9, 47, 0), OperadorCreacion = "Operador",
        }.Con(Ap(1, "6280000", 214.30m, 0, "F-1 electricidad"), Ap(2, "4720021", 45m, 0), Ap(3, "4100007", 0, 259.30m));

        var v = VistaAsientoVM.De(a, [], () => { });

        Assert.Equal("Asiento 13188", v.Titulo);
        Assert.Equal("Compras", v.ColorTipo);
        Assert.Equal(["6280000", "4720021"], v.Debe.Select(x => x.Cuenta));
        Assert.Equal("F-1 electricidad", v.Debe[0].Concepto);
        Assert.Equal("Suministros sintéticos · F-1", v.Debe[1].Concepto);           // sin concepto propio, la descripción del asiento
        Assert.Equal("4100007", Assert.Single(v.Haber).Cuenta);
        Assert.Equal(v.TotalDebe, v.TotalHaber);
        Assert.True(v.Cuadrado);
        Assert.Equal("✓ Cuadrado", v.Pie[0].Valor);
        Assert.Contains(v.Pie, p => p.Etiqueta == "Origen" && p.Valor.EndsWith("CONTABILIZAR_FACTURA · 9.1") && p.TieneAccion);
        Assert.Contains(v.Pie, p => p.Valor == "No necesita revisión");
        Assert.DoesNotContain(v.Pie, p => p.Etiqueta == "Último cambio");
        Assert.Empty(v.Avisos);
    }

    [Fact]
    public void Avisa_de_lo_marcado_para_revisar_y_enseña_el_ultimo_cambio_con_todos_en_la_ayuda()
    {
        var a = new AsientoDiario
        {
            IdAsiento = 7, Ejercicio = Ej, Fecha = new DateTime(2026, 12, 2), Descripcion = "Ajuste sintético", GrabadoEl = new DateTime(2026, 12, 2, 10, 0, 0), OperadorCreacion = "Operador",
            ParaRevisarPor = "Operador", ParaRevisarEl = new DateTime(2026, 12, 3, 8, 0, 0), NotaParaRevisar = "Mirar la cuenta",
        }.Con(Ap(1, "6590000", 10m, 0), Ap(2, "5720001", 0, 9m));
        CambioFichaDiario[] cambios =
        [
            new(new DateTime(2026, 12, 3, 8, 0, 0), "Operador", "Cambia el importe", ""),
            new(new DateTime(2026, 12, 2, 10, 0, 0), "Operador", "Alta del asiento", ""),
        ];

        var v = VistaAsientoVM.De(a, cambios);

        Assert.False(v.Cuadrado);
        Assert.Equal(TonoDatoAsiento.Error, v.Pie[0].Tono);
        Assert.Contains("Mirar la cuenta", Assert.Single(v.Avisos));
        var u = Assert.Single(v.Pie, p => p.Etiqueta == "Último cambio");
        Assert.StartsWith("Cambia el importe", u.Valor);
        Assert.Contains("Alta del asiento", u.Ayuda);
        Assert.DoesNotContain(v.Pie, p => p.TieneAccion);                           // un manual no tiene lote
    }

    [Fact]
    public void Ver_asiento_sin_el_asiento_completo_pinta_lo_que_trae_el_Mayor()
    {
        var a = new AsientoMayor(5, 2026, new DateTime(2026, 3, 1), "Cobro sintético", 0, null, false, null, new DateTime(2026, 3, 1, 9, 0, 0), "Operador", null, null,
            [new LineaAsientoMayor(1, "5720001", "Banco", "Cobro", "F-9", 100m, 0), new LineaAsientoMayor(2, "4300001", "Cliente", "Cobro", null, 0, 100m)]);

        var v = VistaAsientoVM.De(a, []);

        Assert.Equal("Manual", v.Tipo);
        Assert.Equal("5720001", Assert.Single(v.Debe).Cuenta);
        Assert.Contains("Documento F-9", v.Debe[0].Ayuda);
        Assert.Equal("4300001", Assert.Single(v.Haber).Cuenta);
        Assert.True(v.Cuadrado);
    }
}
