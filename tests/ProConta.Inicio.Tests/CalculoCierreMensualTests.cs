using ProConta.Inicio.CierreMensual;
using ProConta.Inicio.Salud;

namespace ProConta.Inicio.Tests;

/// <summary>Reglas de la lista del cierre mensual (contabilidad/procesos/cierre-mensual 2026-12-26), sin BD.</summary>
[Trait("Area", "Inicio")]
public sealed class CalculoCierreMensualTests
{
    private static readonly DateTime Hoy = new(2026, 12, 26);
    // Septiembre acaba un trimestre: sin modelos de la sociedad, el punto de modelos no toca y no estorba.
    private static readonly ModelosInicio SinModelos = new(new HashSet<string>(), [], null);

    /// <summary>Fila «Bancos conciliados» de la Salud con los movimientos de septiembre y, si se pide, alguno sin asiento.</summary>
    private static DatosCierreMensual Datos(int sinAsientoSeptiembre, DateTime? hoy = null)
    {
        var meses = new List<MesBanco> { new("Banco sintético", "5720001", 2026, 9, 10, sinAsientoSeptiembre, sinAsientoSeptiembre > 0 ? new DateTime(2026, 9, 14) : null) };
        var filas = RevisionBancosSinAsiento.Evaluar(meses, 2026, hoy ?? Hoy).Periodos;
        return new DatosCierreMensual(2026, hoy ?? Hoy) { Filas = filas, Modelos = SinModelos };
    }

    private static PuntoMes Punto(ListaCierreMensual l, int mes, PuntoCierre p) => l.Meses[mes - 1].Puntos[(int)p];

    [Fact]
    public void Un_movimiento_sin_asiento_deja_el_punto_en_falta_con_su_detalle_y_al_darle_asiento_pasa_a_hecho()
    {
        var falta = CalculoCierreMensual.Calcular("T01", Datos(1));
        var p = Punto(falta, 9, PuntoCierre.Movimientos);
        Assert.Equal(EstadoPunto.Falta, p.Estado);
        Assert.Contains("1 de 10 movimientos sin asiento", p.Detalle);
        Assert.Contains("Banco sintético", p.Detalle);
        Assert.Equal(EstadoMes.Faltan, falta.Meses[8].Estado);
        Assert.NotNull(falta.Meses[8].NoSePuedeMarcar);

        var hecho = CalculoCierreMensual.Calcular("T01", Datos(0));
        Assert.Equal(EstadoPunto.Hecho, Punto(hecho, 9, PuntoCierre.Movimientos).Estado);
    }

    [Fact]
    public void Cada_punto_tiene_la_pantalla_que_lo_resuelve()
    {
        Assert.Equal(14, CatalogoPuntosCierre.Todos.Count);
        Assert.Equal(CatalogoPuntosCierre.Todos.Count, CatalogoPuntosCierre.Todos.Select(d => d.Clave).Distinct().Count());
        for (var i = 0; i < CatalogoPuntosCierre.Todos.Count; i++) Assert.Equal((PuntoCierre)i, CatalogoPuntosCierre.Todos[i].Punto);
        Assert.All(CatalogoPuntosCierre.Todos.Where(d => d.Punto != PuntoCierre.Salud), d => Assert.NotEqual(PantallaSalud.Ninguna, d.Destino.Pantalla));
        Assert.All(CatalogoPuntosCierre.Todos, d => Assert.True(d.Clave.Length <= 20));
    }

    [Fact]
    public void Una_nota_deja_de_contar_como_pendiente_solo_en_su_mes()
    {
        var meses = new List<MesBanco>
        {
            new("Banco sintético", "5720001", 2026, 9, 10, 1, new DateTime(2026, 9, 14)),
            new("Banco sintético", "5720001", 2026, 10, 10, 1, new DateTime(2026, 10, 14)),
        };
        var datos = new DatosCierreMensual(2026, Hoy)
        {
            Filas = RevisionBancosSinAsiento.Evaluar(meses, 2026, Hoy).Periodos,
            Modelos = SinModelos,
            Notas = [new NotaPunto(9, "mov", "Comisión que el banco devuelve en octubre", "operador.prueba", new DateTime(2026, 10, 5))],
        };
        var l = CalculoCierreMensual.Calcular("T01", datos);
        var septiembre = Punto(l, 9, PuntoCierre.Movimientos);
        Assert.Equal(EstadoPunto.DadoPorBueno, septiembre.Estado);
        Assert.Equal("Comisión que el banco devuelve en octubre", septiembre.Nota!.Nota);
        Assert.False(septiembre.Pendiente);
        Assert.Null(l.Meses[8].NoSePuedeMarcar);
        Assert.Equal(EstadoMes.ListoParaRevisar, l.Meses[8].Estado);
        Assert.Equal(EstadoPunto.Falta, Punto(l, 10, PuntoCierre.Movimientos).Estado);
    }

    [Fact]
    public void Una_nota_no_cambia_un_punto_que_ya_esta_hecho()
    {
        var datos = Datos(0) with { Notas = [new NotaPunto(9, "mov", "Ya no hace falta", null, Hoy)] };
        Assert.Equal(EstadoPunto.Hecho, Punto(CalculoCierreMensual.Calcular("T01", datos), 9, PuntoCierre.Movimientos).Estado);
    }

    [Fact]
    public void Un_mes_en_curso_o_futuro_no_se_puede_marcar()
    {
        var l = CalculoCierreMensual.Calcular("T01", Datos(0, new DateTime(2026, 9, 20)));
        var septiembre = l.Meses[8];
        Assert.False(septiembre.Terminado);
        Assert.Equal(EstadoMes.EnCurso, septiembre.Estado);
        Assert.Equal(EstadoPunto.EnCurso, septiembre.Puntos[(int)PuntoCierre.Movimientos].Estado);
        Assert.Contains("todavía no ha terminado", septiembre.NoSePuedeMarcar);
        var octubre = l.Meses[9];
        Assert.Equal(EstadoMes.SinEmpezar, octubre.Estado);
        Assert.All(octubre.Puntos, p => Assert.Equal(EstadoPunto.NoToca, p.Estado));
        Assert.NotNull(octubre.NoSePuedeMarcar);
    }

    [Fact]
    public void Los_puntos_de_fin_de_trimestre_solo_tocan_en_marzo_junio_septiembre_y_diciembre()
    {
        var iva = RevisionPlazosIva.Evaluar(new HashSet<int> { 2026 }, 2026, [new LiquidacionIva(2026, new DateTime(2026, 3, 31))], Hoy, (_, _) => null).Periodos;
        var l = CalculoCierreMensual.Calcular("T01", new DatosCierreMensual(2026, Hoy) { Filas = iva });
        foreach (var mes in new[] { 1, 2, 4, 5, 7, 8, 10, 11 })
        {
            Assert.Equal(EstadoPunto.NoToca, Punto(l, mes, PuntoCierre.Iva).Estado);
            Assert.Equal(EstadoPunto.NoToca, Punto(l, mes, PuntoCierre.Modelos).Estado);
        }
        Assert.Equal(EstadoPunto.Hecho, Punto(l, 3, PuntoCierre.Iva).Estado);
        Assert.Equal("1", Punto(l, 3, PuntoCierre.Iva).Pantalla.Periodo);
        Assert.Equal(EstadoPunto.Falta, Punto(l, 6, PuntoCierre.Iva).Estado);
        // Los modelos por defecto (303) del 2T sin presentar.
        var modelos = Punto(l, 6, PuntoCierre.Modelos);
        Assert.Equal(EstadoPunto.Falta, modelos.Estado);
        Assert.Contains("303", modelos.Detalle);
        Assert.Equal(PantallaSalud.ModelosTributarios, modelos.Pantalla.Pantalla);
        Assert.Equal("2T", modelos.Pantalla.Periodo);
    }

    [Fact]
    public void La_amortizacion_solo_toca_cuando_acaba_su_periodo()
    {
        AsientoAmortizacion A(int mes) => new(2026, new DateTime(2026, mes, 28), 100m);
        var trimestral = RevisionAmortizaciones.Evaluar(2026, [A(3), A(6)], 2, Hoy, PeriodicidadAmortizacion.Trimestral).Periodos;
        var l = CalculoCierreMensual.Calcular("T01", new DatosCierreMensual(2026, Hoy) { Filas = trimestral });
        Assert.Equal(EstadoPunto.NoToca, Punto(l, 2, PuntoCierre.Amortizacion).Estado);
        Assert.Equal(EstadoPunto.Hecho, Punto(l, 3, PuntoCierre.Amortizacion).Estado);
        Assert.Equal(EstadoPunto.Falta, Punto(l, 9, PuntoCierre.Amortizacion).Estado);

        var anual = RevisionAmortizaciones.Evaluar(2025, [], 2, Hoy).Periodos;
        var l2 = CalculoCierreMensual.Calcular("T01", new DatosCierreMensual(2025, Hoy) { Filas = anual });
        Assert.Equal(EstadoPunto.NoToca, Punto(l2, 6, PuntoCierre.Amortizacion).Estado);
        Assert.Equal(EstadoPunto.Falta, Punto(l2, 12, PuntoCierre.Amortizacion).Estado);

        // Sin activos ni asientos de amortización no hay fila: no toca.
        Assert.Equal(EstadoPunto.NoToca, Punto(CalculoCierreMensual.Calcular("T01", new DatosCierreMensual(2026, Hoy)), 12, PuntoCierre.Amortizacion).Estado);
    }

    [Fact]
    public void Un_mes_revisado_con_un_asiento_grabado_despues_pasa_a_cambiado_y_lo_ensena()
    {
        var revision = new RevisionMes(9, new DateTime(2026, 10, 3, 9, 0, 0), "operador.prueba");
        var cambio = new AsientoCambiado(9120, new DateTime(2026, 9, 22), "Alquiler", CambioAsiento.Grabado, new DateTime(2026, 12, 2, 10, 15, 0), "otro.operador");
        var datos = Datos(0) with { Revisiones = [revision], Cambios = [cambio] };
        var mes = CalculoCierreMensual.Calcular("T01", datos).Meses[8];
        Assert.Equal(EstadoMes.CambiadoTrasRevisar, mes.Estado);
        var texto = Assert.Single(mes.Cambios).Texto;
        Assert.Equal("Asiento 9120 del 22/09/2026, grabado el 02/12/2026 a las 10:15 por otro.operador (Alquiler)", texto);

        // Sin cambios, revisado; sin la marca (quitada), vuelve a pendiente de revisar.
        Assert.Equal(EstadoMes.Revisado, CalculoCierreMensual.Calcular("T01", Datos(0) with { Revisiones = [revision] }).Meses[8].Estado);
        Assert.Equal(EstadoMes.ListoParaRevisar, CalculoCierreMensual.Calcular("T01", Datos(0) with { Cambios = [cambio] }).Meses[8].Estado);
    }

    [Fact]
    public void Una_lectura_fallida_sale_en_su_punto_como_falta_explicada()
    {
        var datos = new DatosCierreMensual(2026, Hoy) { Errores = new Dictionary<PuntoCierre, string> { [PuntoCierre.Compras] = "La base de datos no responde." } };
        var p = Punto(CalculoCierreMensual.Calcular("T01", datos), 9, PuntoCierre.Compras);
        Assert.Equal(EstadoPunto.Falta, p.Estado);
        Assert.StartsWith("No he podido comprobarlo: La base de datos no responde.", p.Detalle);
    }

    [Fact]
    public void Las_facturas_de_compra_cuentan_solo_en_el_mes_de_su_fecha()
    {
        var datos = new DatosCierreMensual(2026, Hoy) { Compras = [new PendienteCierre(new DateTime(2026, 9, 3), "Proveedor sintético F-1", 121m)] };
        var l = CalculoCierreMensual.Calcular("T01", datos);
        var sep = Punto(l, 9, PuntoCierre.Compras);
        Assert.Equal(EstadoPunto.Falta, sep.Estado);
        Assert.Contains("1 factura de compra sin contabilizar por 121,00 €", sep.Detalle);
        Assert.Equal(EstadoPunto.Hecho, Punto(l, 8, PuntoCierre.Compras).Estado);
    }

    [Fact]
    public void La_nota_es_obligatoria_y_cabe_en_200_caracteres()
    {
        Assert.NotNull(ServicioCierreMensual.ComprobarNota("  "));
        Assert.NotNull(ServicioCierreMensual.ComprobarNota(new string('x', 201)));
        Assert.Null(ServicioCierreMensual.ComprobarNota("Lo revisa la gestoría"));
    }
}
