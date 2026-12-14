using ProConta.Facturacion.Ventas;

namespace ProConta.Facturacion.Tests;

/// <summary>
/// Impuesto turístico de Cataluña sin BD (facturacion/reservas/impuesto-turistico 2026-12-14): cálculo del semestre, tope de noches, menores,
/// exentas, anuladas y sin personas, reserva que cruza de semestre, totales por piso, lectura del informe de reservas de Avaibook y cruce de
/// los dos ficheros. Datos inventados.
/// </summary>
[Trait("Area", "Facturacion")]
public sealed class ImpuestoTuristicoTests
{
    private static readonly ParametrosImpuestoTuristico Parametros = new(
    [
        new(1, "Castelldefels", "ET4", new DateTime(2026, 4, 1), 1.75m, 0m, "Ley"),
        new(2, "Castelldefels", "ET4", new DateTime(2026, 10, 1), 1.75m, 1.75m, "Recargo"),
        new(3, "Castelldefels", "ET4", new DateTime(2027, 4, 1), 2.5m, 2.4m, "A confirmar"),
    ]);

    private static readonly IReadOnlyDictionary<int, (string Nombre, string? Municipio)> Pisos = new Dictionary<int, (string, string?)>
    {
        [10] = ("Piso A", "CASTELLDEFELS"),
        [11] = ("Piso B", "Castelldefels"),
        [12] = ("Piso de Madrid", "Madrid"),
    };

    private static readonly IReadOnlyDictionary<int, string> Origenes = new Dictionary<int, string> { [1] = "Airbnb", [2] = "Booking" };

    private static int _id;

    private static VentaPorFacturar Venta(int activo, DateTime entrada, int noches, int? personas, int? menores = null, bool exenta = false, bool anulada = false)
    {
        var v = new VentaPorFacturar
        {
            IdSociedad = "T01", IdOrigenVenta = 1, IdActivo = activo, FechaReferencia = entrada, FechaFin = entrada.AddDays(noches), Cantidad = noches,
            Personas = personas, Menores = menores, EstanciaExenta = exenta, MotivoExencion = exenta ? "Motivos de salud" : null, Anulada = anulada,
        };
        v.IdVentaPorFacturar = ++_id;
        return v;
    }

    [Fact]
    public void LosSemestresVanDeAbrilASeptiembreYDeOctubreAMarzoConSuPlazo()
    {
        var s = SemestreTuristico.De(new DateTime(2026, 12, 14));
        Assert.Equal(new DateTime(2026, 10, 1), s.Inicio);
        Assert.Equal(new DateTime(2027, 3, 31), s.Fin);
        Assert.Equal(new DateTime(2027, 4, 1), s.PlazoDesde);
        Assert.Equal(new DateTime(2027, 4, 20), s.PlazoHasta);
        Assert.Equal(new DateTime(2026, 4, 1), SemestreTuristico.De(new DateTime(2026, 9, 30)).Inicio);
        Assert.Equal(new DateTime(2025, 10, 1), SemestreTuristico.De(new DateTime(2026, 2, 1)).Inicio);
        Assert.Equal(new DateTime(2026, 10, 20), SemestreTuristico.De(new DateTime(2026, 5, 1)).PlazoHasta);
    }

    [Fact]
    public void DosSemestresConTarifasDistintasUsanLaVigenteElDiaDeEntrada()
    {
        var verano = Venta(10, new DateTime(2026, 7, 1), 3, 2);
        var otono = Venta(10, new DateTime(2026, 10, 5), 3, 2);
        var i1 = ServicioImpuestoTuristico.Calcular(SemestreTuristico.De(verano.FechaReferencia), [verano, otono], Pisos, Origenes, Parametros);
        var i2 = ServicioImpuestoTuristico.Calcular(SemestreTuristico.De(otono.FechaReferencia), [verano, otono], Pisos, Origenes, Parametros);
        Assert.Equal(6, i1.Estancias);
        Assert.Equal(10.50m, i1.Cuota);
        Assert.Equal(0m, i1.Recargo);
        Assert.Equal(6, i2.Estancias);
        Assert.Equal(10.50m, i2.Cuota);
        Assert.Equal(10.50m, i2.Recargo);
        Assert.Equal(21.00m, i2.Total);
    }

    [Fact]
    public void ElTopeDeSieteNochesYLosMenoresReducenLasEstancias()
    {
        var larga = Venta(10, new DateTime(2026, 11, 2), 10, 4, menores: 1);
        var l = ServicioImpuestoTuristico.Linea(larga, "Piso A", "Castelldefels", "Airbnb", Parametros);
        Assert.Equal(10, l.Noches);
        Assert.Equal(7, l.NochesGravadas);
        Assert.Equal(21, l.Estancias);
        Assert.Equal(7, l.EstanciasExentas);
        Assert.Equal(36.75m, l.Cuota);
        Assert.Equal(36.75m, l.Recargo);
        Assert.Contains("Tope de 7 noches", l.Observaciones);
    }

    [Fact]
    public void ExentasAnuladasYSinPersonasNoSuman()
    {
        var normal = Venta(10, new DateTime(2026, 11, 2), 2, 2);
        var exenta = Venta(10, new DateTime(2026, 11, 5), 2, 3, exenta: true);
        var anulada = Venta(10, new DateTime(2026, 11, 8), 2, 2, anulada: true);
        var sinPersonas = Venta(11, new DateTime(2026, 11, 9), 2, null);
        var informe = ServicioImpuestoTuristico.Calcular(SemestreTuristico.De(normal.FechaReferencia), [normal, exenta, anulada, sinPersonas], Pisos, Origenes, Parametros);
        Assert.Equal(4, informe.Reservas);
        Assert.Equal(2, informe.FueraDelCalculo);
        Assert.Equal(1, informe.SinPersonas);
        Assert.Equal(4, informe.Estancias);
        Assert.Equal(7.00m, informe.Cuota);
        Assert.Equal(7.00m, informe.Recargo);
        var lExenta = informe.Lineas.Single(l => l.IdVentaPorFacturar == exenta.IdVentaPorFacturar);
        Assert.Equal(0m, lExenta.Total);
        Assert.Contains("Estancia exenta: Motivos de salud", lExenta.Observaciones);
        Assert.Contains("Faltan las personas", informe.Lineas.Single(l => l.IdVentaPorFacturar == sinPersonas.IdVentaPorFacturar).Observaciones);
    }

    [Fact]
    public void UnaReservaQueCruzaDeSemestreCuentaEnteraEnElDeSuEntrada()
    {
        var cruza = Venta(10, new DateTime(2027, 3, 29), 5, 2);
        var marzo = ServicioImpuestoTuristico.Calcular(SemestreTuristico.De(new DateTime(2027, 3, 1)), [cruza], Pisos, Origenes, Parametros);
        var abril = ServicioImpuestoTuristico.Calcular(SemestreTuristico.De(new DateTime(2027, 4, 1)), [cruza], Pisos, Origenes, Parametros);
        Assert.Equal(10, marzo.Estancias);
        Assert.Equal(17.50m, marzo.Cuota);
        Assert.Contains("Sale en el semestre siguiente: cuenta entera aquí", marzo.Lineas.Single().Observaciones);
        Assert.Equal(0, abril.Reservas);
    }

    [Fact]
    public void LosTotalesPorPisoSonLaSumaDeSusReservasYSoloEntranMunicipiosConTarifa()
    {
        var ventas = new[]
        {
            Venta(10, new DateTime(2026, 10, 3), 3, 3), Venta(10, new DateTime(2026, 12, 1), 2, 1),
            Venta(11, new DateTime(2027, 1, 7), 9, 2, menores: 2), Venta(11, new DateTime(2027, 2, 10), 1, 5, menores: 1),
            Venta(12, new DateTime(2026, 11, 1), 3, 2),
        };
        var informe = ServicioImpuestoTuristico.Calcular(SemestreTuristico.De(new DateTime(2026, 10, 1)), ventas, Pisos, Origenes, Parametros);
        Assert.Equal(["Piso A", "Piso B"], informe.Pisos.Select(p => p.Piso));
        foreach (var p in informe.Pisos)
        {
            Assert.Equal(p.Lineas.Where(l => l.Suma).Sum(l => l.Cuota), p.Cuota);
            Assert.Equal(p.Lineas.Where(l => l.Suma).Sum(l => l.Recargo), p.Recargo);
        }
        Assert.Equal(informe.Pisos.Sum(p => p.Total), informe.Total);
        Assert.Equal(informe.Total, informe.Cifras950.Sum(c => c.Total));
        Assert.Equal("Castelldefels", informe.Pisos[0].Municipio);
        // Piso B: la reserva de 9 noches con 2 menores de 2 personas no paga, pero sus estancias exentas cuentan en el 950.
        var b = informe.Cifras950.Single(c => c.Piso == "Piso B");
        Assert.Equal(4, b.Estancias);
        Assert.Equal(15, b.EstanciasExentas);
    }

    [Fact]
    public void ElRedondeoEsPorReservaACentimos()
    {
        var p = new ParametrosImpuestoTuristico([new(1, "Castelldefels", "ET4", new DateTime(2026, 1, 1), 0.125m, 0m, null)]);
        var l = ServicioImpuestoTuristico.Linea(Venta(10, new DateTime(2026, 5, 1), 1, 1), "Piso A", "Castelldefels", "Airbnb", p);
        Assert.Equal(0.13m, l.Cuota);
    }

    // ------------------------------------------------------------ ficheros de Avaibook

    private static readonly string?[] CabeceraReservas =
        ["Id", "Estado", "Alojamiento", "Entrada", "Salida", "Adultos", "Niños", "Bebés", "Importe", "Referencia ID", "Cliente"];

    private static IReadOnlyList<IReadOnlyList<string?>> Reservas() =>
    [
        CabeceraReservas,
        ["AAAA000001", "CONFIRMADA", "Piso Inventado", "2026-11-02", "2026-11-05", "2", "1", "0", "300", "5550001", "Cliente Inventado"],
        ["AAAA000002", "ANULADA", "Piso Inventado", "2026-11-10", "2026-11-12", "2", "0", "0", "200", "5550002", "Otro Inventado"],
        ["AAAA000003", "CONFIRMADA", "Piso Inventado", "2026-12-01", "2026-12-03", "3", "0", "1", "250", "", "Tercero Inventado"],
    ];

    [Fact]
    public void ElInformeDeReservasSeLeePorSusColumnasYAvisaDeLasQueFaltan()
    {
        Assert.True(InformeReservasAvaibook.EsInforme(CabeceraReservas));
        var r = InformeReservasAvaibook.Leer(Reservas());
        Assert.Equal(3, r.Count);
        Assert.Equal(new DateTime(2026, 11, 2), r[0].Entrada);
        Assert.Equal(3, r[0].Personas);
        Assert.Equal("5550001", r[0].ReferenciaId);
        Assert.True(r[1].Cancelada);
        Assert.Null(r[2].ReferenciaId);
        Assert.Equal(1, r[2].Bebes);
        var ex = Assert.Throws<FormatException>(() => InformeReservasAvaibook.Leer([["Id", "Estado", "Entrada"]]));
        Assert.Contains("Referencia ID", ex.Message);
    }

    private static ViajeroAvaibook Viajero(string nacimiento) =>
        new("Nombre", "Inventado", null, DateTime.ParseExact(nacimiento, "yyyyMMdd", null), null, null, null, null, null);

    [Fact]
    public void ElCruceCompletaPersonasYMenoresSegunLaFiabilidadYRespetaLoApuntadoAMano()
    {
        var sinNada = Venta(10, new DateTime(2026, 11, 2), 3, null);
        sinNada.Referencia = "5550001";
        var conViajeros = Venta(10, new DateTime(2026, 12, 1), 2, 3);
        var aMano = Venta(11, new DateTime(2026, 12, 20), 2, 2, menores: 0);
        aMano.OrigenMenores = OrigenOcupacion.Mano;
        var reservas = InformeReservasAvaibook.Leer(Reservas());
        var viajeros = new List<ReservaViajerosAvaibook>
        {
            // Todos registrados (3 personas + 1 bebé): uno de 15 años es menor aunque Avaibook lo cuente como adulto.
            new("AAAA000003", new DateTime(2026, 12, 1), new DateTime(2026, 12, 3), [Viajero("19800101"), Viajero("19820101"), Viajero("20110601"), Viajero("20260101")]),
            new("BBBB000009", new DateTime(2026, 12, 20), new DateTime(2026, 12, 22), [Viajero("19800101"), Viajero("20150101")]),
            new("CCCC000001", new DateTime(2025, 1, 1), new DateTime(2025, 1, 3), [Viajero("19800101")]),
        };
        var a = ImportadorFicherosAvaibook.Analizar([sinNada, conViajeros, aMano], [], reservas, viajeros, 17);

        Assert.Equal(3, a.Cruzadas);
        Assert.Equal(1, a.Anuladas);
        Assert.Equal(1, a.PersonasCompletadas);
        Assert.Equal(1, a.MenoresPorEdad);
        Assert.Equal(1, a.MenoresPorNinos);
        Assert.Equal(1, a.Respetadas);
        Assert.Single(a.NoEncontradas);

        var c1 = a.Cambios.Single(c => c.IdVentaPorFacturar == sinNada.IdVentaPorFacturar);
        Assert.Equal(3, c1.Personas);
        Assert.Equal(OrigenOcupacion.Excel, c1.OrigenPersonas);
        Assert.Equal(1, c1.Menores);
        Assert.Equal(OrigenOcupacion.Ninos, c1.OrigenMenores);
        Assert.Equal("AAAA000001", c1.IdAvaibook);

        var c2 = a.Cambios.Single(c => c.IdVentaPorFacturar == conViajeros.IdVentaPorFacturar);
        Assert.Equal(1, c2.Menores);
        Assert.Equal(OrigenOcupacion.Edad, c2.OrigenMenores);

        // Lo apuntado a mano no cambia: solo se guarda el código de Avaibook.
        var c3 = a.Cambios.Single(c => c.IdVentaPorFacturar == aMano.IdVentaPorFacturar);
        Assert.Equal(0, c3.Menores);
        Assert.Equal(OrigenOcupacion.Mano, c3.OrigenMenores);
        Assert.Equal("BBBB000009", c3.IdAvaibook);
    }

    [Fact]
    public void SiLasPersonasNoCoincidenMandaElExcelSalvoLoApuntadoAMano()
    {
        var delApi = Venta(10, new DateTime(2026, 11, 2), 3, 5);
        delApi.OrigenPersonas = OrigenOcupacion.Avaibook;
        delApi.IdAvaibook = "AAAA000001";
        var a = ImportadorFicherosAvaibook.Analizar([delApi], [], InformeReservasAvaibook.Leer(Reservas()).Take(1).ToList(), [], 17);
        Assert.Equal(1, a.PersonasDistintas);
        var c = Assert.Single(a.Cambios);
        Assert.Equal(3, c.Personas);
        Assert.Equal(OrigenOcupacion.Excel, c.OrigenPersonas);

        var aMano = Venta(10, new DateTime(2026, 11, 2), 3, 5);
        aMano.OrigenPersonas = OrigenOcupacion.Mano;
        aMano.IdAvaibook = "AAAA000001";
        var b = ImportadorFicherosAvaibook.Analizar([aMano], [], InformeReservasAvaibook.Leer(Reservas()).Take(1).ToList(), [], 17);
        Assert.Equal(1, b.PersonasDistintas);
        Assert.All(b.Cambios, x => Assert.Equal(5, x.Personas));
    }

    [Fact]
    public void UnDatoMenosFiableNoPisaAUnoMasFiable()
    {
        var v = Venta(10, new DateTime(2026, 11, 2), 3, 3, menores: 1);
        v.OrigenMenores = OrigenOcupacion.Edad;
        v.IdAvaibook = "AAAA000001";
        var a = ImportadorFicherosAvaibook.Analizar([v], [], InformeReservasAvaibook.Leer(Reservas()).Take(1).ToList(), [], 17);
        Assert.Empty(a.Cambios);
        Assert.False(a.HayCambios);
    }
}
