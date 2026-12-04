using ProConta.Contabilidad.Asientos;
using ProConta.Contabilidad.Diario;
using ProConta.Contabilidad.ListaAsientos;

namespace ProConta.Contabilidad.Tests;

/// <summary>La pantalla Asientos sin BD (contabilidad/pantalla-de-asientos): vistas rápidas, filtros, recuentos y grupos.</summary>
[Trait("Area", "Contabilidad")]
public class ListaAsientosTests
{
    private static readonly EjercicioDiario E2026 = new(9001, 2026, false, 4);
    private static readonly DateTime Hoy = new(2026, 12, 4);   // viernes
    private static int _id;

    private static AsientoDiario Asiento(int id, DateTime fecha, DateTime grabado, string? motor = null, string? codigo = null, string? clave = null,
        bool modificado = false, bool corregido = false, string? revisadoPor = null, string? paraRevisar = null, string operador = "ronald", decimal importe = 100m)
    {
        var a = new AsientoDiario
        {
            IdAsiento = id, Ejercicio = E2026, Fecha = fecha, Descripcion = $"Asiento {id}", EsAutomatico = motor is not null, MotorPropietario = motor,
            CodigoProceso = codigo, ClaveEjecucion = clave ?? (motor is null ? null : $"{id}"), GrabadoEl = grabado, OperadorCreacion = operador,
            ModificadoAMano = modificado, CorregidoAMano = corregido, RevisadoPor = revisadoPor, ParaRevisarPor = paraRevisar, Version = 1,
        };
        return a.Con(
            new ApunteDiario { IdApunte = ++_id, Orden = 1, Cuenta = "6290001", NombreCuenta = "Otros servicios", Debe = importe },
            new ApunteDiario { IdApunte = ++_id, Orden = 2, Cuenta = "5720001", NombreCuenta = "Banco", Haber = importe });
    }

    private static List<AsientoDiario> Datos() =>
    [
        Asiento(1, new DateTime(2026, 12, 4), new DateTime(2026, 12, 4, 9, 30, 0)),                                            // manual de hoy
        Asiento(2, new DateTime(2026, 12, 3), new DateTime(2026, 12, 3, 18, 0, 0), "facturacion/factura-venta"),               // venta de ayer, sin tocar
        Asiento(3, new DateTime(2026, 9, 30), new DateTime(2026, 12, 1, 10, 0, 0), "compras/factura-compra", modificado: true, corregido: true),  // lunes, 3T
        Asiento(4, new DateTime(2026, 11, 2), new DateTime(2026, 11, 30, 8, 0, 0), revisadoPor: "ronald", operador: "otro"),  // manual revisado
        Asiento(5, new DateTime(2026, 10, 1), new DateTime(2026, 10, 1, 8, 0, 0), "contabilidad/procesos/liquidacion-iva", "REGULARIZACION_PRORRATA",
            "2026.1", paraRevisar: "ronald", importe: 50m),
        Asiento(6, new DateTime(2026, 10, 1), new DateTime(2026, 10, 1, 8, 0, 0), "contabilidad/procesos/liquidacion-iva", "LIQUIDACION_IVA", "2026T3.1"),
        Asiento(7, new DateTime(2026, 10, 1), new DateTime(2026, 10, 1, 8, 0, 0), "contabilidad/procesos/liquidacion-iva", "LIQUIDACION_IVA", "2026T3.2"),
    ];

    private static int[] Ids(VistaAsientos vista, FiltroAsientos? filtro = null) =>
        CalculadoraAsientos.Filtrar(Datos(), (filtro ?? new FiltroAsientos()) with { Vista = vista }, Hoy).Select(a => a.IdAsiento).Order().ToArray();

    [Fact]
    public void Las_vistas_por_fecha_de_grabacion_usan_el_dia_de_hoy()
    {
        Assert.Equal([1], Ids(VistaAsientos.Hoy));
        Assert.Equal([2], Ids(VistaAsientos.Ayer));
        Assert.Equal([1, 2, 3, 4], Ids(VistaAsientos.EstaSemana));             // desde el lunes 30/11
        Assert.Equal([1, 2, 3], Ids(VistaAsientos.EsteMes));
        Assert.Equal(7, Ids(VistaAsientos.Todos).Length);
        // La lista va del último grabado al primero.
        Assert.Equal([1, 2, 3, 4], CalculadoraAsientos.Filtrar(Datos(), new FiltroAsientos(), Hoy).Take(4).Select(a => a.IdAsiento));
    }

    [Fact]
    public void Para_revisar_solo_cuenta_lo_no_revisado_y_el_automatico_sin_tocar_cuenta_como_revisado()
    {
        Assert.Equal([5], Ids(VistaAsientos.MarcadosParaRevisar));
        Assert.Equal([3], Ids(VistaAsientos.Modificados));
        Assert.Equal([3], Ids(VistaAsientos.CorregidosAMano));
        Assert.Equal([3], Ids(VistaAsientos.FechaEnOtroTrimestre));             // 30/09 grabado en diciembre
        Assert.Equal([1], Ids(VistaAsientos.Manuales));                         // el 4 está revisado
        Assert.Equal([1, 3, 5], Ids(VistaAsientos.SinRevisar));                 // el 2, 6 y 7: automáticos sin tocar
        Assert.Equal([4], Ids(VistaAsientos.Revisados));                        // solo la marca puesta a mano
        Assert.Equal(EstadoRevision.RevisadoDeEntrada, Datos()[1].Revision);
    }

    [Fact]
    public void Los_recuentos_respetan_los_filtros_y_el_tipo_admite_el_proceso()
    {
        var recuentos = CalculadoraAsientos.Recuentos(Datos(), new FiltroAsientos { Tipo = "Procesos" }, Hoy);
        Assert.Equal((3, 1, 1), (recuentos[VistaAsientos.Todos], recuentos[VistaAsientos.SinRevisar], recuentos[VistaAsientos.MarcadosParaRevisar]));
        Assert.Equal([6, 7], Ids(VistaAsientos.Todos, new FiltroAsientos { Tipo = "Liquidación de IVA" }));
        Assert.Equal([5], Ids(VistaAsientos.Todos, new FiltroAsientos { Tipo = "Regularización de la prorrata" }));
        Assert.Equal("Regularización de la prorrata", CalculadoraAsientos.Tipo(Datos()[4]));
        Assert.Equal(["Manual", "Ventas", "Compras", "Bancos", "Nóminas", "ContaSol", "Procesos", "Liquidación de IVA", "Regularización de la prorrata"],
            CalculadoraAsientos.Tipos(Datos()));

        Assert.Equal([4], Ids(VistaAsientos.Todos, new FiltroAsientos { Operador = "OTRO" }));
        Assert.Equal([5, 6, 7], Ids(VistaAsientos.Todos, new FiltroAsientos { FechaDesde = new DateTime(2026, 10, 1), FechaHasta = new DateTime(2026, 10, 31) }));
        Assert.Equal([3, 4], Ids(VistaAsientos.Todos, new FiltroAsientos { GrabadoDesde = new DateTime(2026, 11, 30), GrabadoHasta = new DateTime(2026, 12, 1) }));
        Assert.Equal([5], Ids(VistaAsientos.Todos, new FiltroAsientos { Texto = "50,00" }));
        Assert.Equal([3], Ids(VistaAsientos.Todos, new FiltroAsientos { Texto = "#3" }));
        Assert.Equal([1, 2, 3, 4, 5, 6, 7], Ids(VistaAsientos.Todos, new FiltroAsientos { Texto = "otros servicios" }));
    }

    [Fact]
    public void Agrupa_por_dia_tipo_o_lote_con_subtotal()
    {
        var lista = CalculadoraAsientos.Filtrar(Datos(), new FiltroAsientos(), Hoy);
        var porDia = CalculadoraAsientos.Agrupar(lista, AgrupacionAsientos.DiaGrabacion);
        Assert.Equal(5, porDia.Count);
        Assert.Equal((3, 250m), (porDia[^1].Numero, porDia[^1].Importe));     // los tres del 1/10
        var porTipo = CalculadoraAsientos.Agrupar(lista, AgrupacionAsientos.Tipo);
        Assert.Equal(2, porTipo.Single(g => g.Titulo == "Manual").Numero);
        var porLote = CalculadoraAsientos.Agrupar(lista, AgrupacionAsientos.Lote);
        Assert.Equal(2, porLote.Single(g => g.Clave == "LIQUIDACION_IVA · 2026T3").Numero);
        Assert.True(CalculadoraAsientos.MismoLote(Datos()[5], Datos()[6]));
        Assert.False(CalculadoraAsientos.MismoLote(Datos()[4], Datos()[5]));

        var resumen = CalculadoraAsientos.ResumenPorTipo(lista);
        Assert.Equal(("Liquidación de IVA", 2, 200m), (resumen[0].Tipo, resumen[0].Asientos, resumen[0].Importe));
    }

    [Fact]
    public void Hoy_en_Madrid_cambia_de_dia_a_medianoche_de_Madrid()
    {
        // 23:30 UTC del 3/12 son las 00:30 del 4/12 en Madrid (invierno, UTC+1).
        Assert.Equal(new DateTime(2026, 12, 4), CalculadoraAsientos.HoyEnMadrid(new DateTimeOffset(2026, 12, 3, 23, 30, 0, TimeSpan.Zero)));
        // 22:30 UTC del 3/7 son las 00:30 del 4/7 (verano, UTC+2).
        Assert.Equal(new DateTime(2026, 7, 4), CalculadoraAsientos.HoyEnMadrid(new DateTimeOffset(2026, 7, 3, 22, 30, 0, TimeSpan.Zero)));
    }
}
