using ProConta.Facturacion.Facturas;
using ProConta.Facturacion.Programadas.Revision;

namespace ProConta.Facturacion.Tests;

/// <summary>Cálculo sin BD de la revisión de renta IPC/IRAV (facturacion/contratos 2026-12-04 19:12).</summary>
[Trait("Area", "Facturacion")]
public sealed class RevisionRentaTests
{
    private static LineaFacturaVenta Linea(string nombre, decimal precio, decimal iva = 21m, bool suplido = false, bool revisa = true, decimal cantidad = 1m)
    {
        var l = new LineaFacturaVenta { Nombre = nombre, PrecioUnitario = precio, TipoIva = iva, EsSuplido = suplido, RevisaIndice = revisa, Cantidad = cantidad, CuentaContable = "7520001" };
        l.Recalcular();
        return l;
    }

    [Theory]
    [InlineData(1000, 3.0, 1030.00)]
    [InlineData(850, 2.57, 871.85)]        // 871,845 → 871,85 (AwayFromZero)
    [InlineData(612.5, 4.9, 642.51)]       // 642,5125 → 642,51
    [InlineData(1000, -0.5, 995.00)]       // un índice negativo baja la renta
    [InlineData(0.5, 1.0, 0.51)]           // 0,505 → 0,51 (AwayFromZero, no al par)
    public void NuevoPrecioRedondeaAlCentimoPorLinea(decimal precio, decimal pct, decimal esperado) =>
        Assert.Equal(esperado, CalculoRevision.NuevoPrecio(precio, pct));

    [Fact]
    public void SoloSeRevisanLasLineasMarcadasYNuncaLosSuplidos()
    {
        var lineas = new[] { Linea("Renta", 1000m), Linea("Plaza de garaje", 100m, revisa: false), Linea("IBI", 50m, iva: 0m, suplido: true) };
        var r = CalculoRevision.Lineas(lineas, 3m);
        Assert.Equal(1030m, r[0].PrecioNuevo);
        Assert.Equal(100m, r[1].PrecioNuevo);
        Assert.False(r[2].Revisa);
        Assert.Equal(50m, r[2].PrecioNuevo);
        var (actual, nueva) = CalculoRevision.Rentas(r);
        Assert.Equal(1100m, actual);   // los suplidos no son renta
        Assert.Equal(1130m, nueva);
    }

    [Fact]
    public void LaMarcaDeLaRevisionMandaSobreLaDeLaProgramada()
    {
        var lineas = new[] { Linea("Renta", 1000m), Linea("Garaje", 100m, revisa: false) };
        typeof(LineaFacturaVenta).GetProperty(nameof(LineaFacturaVenta.NumeroLinea))!.SetValue(lineas[0], 1);
        typeof(LineaFacturaVenta).GetProperty(nameof(LineaFacturaVenta.NumeroLinea))!.SetValue(lineas[1], 2);
        var r = CalculoRevision.Lineas(lineas, 3m, new Dictionary<int, bool> { [1] = false, [2] = true });
        Assert.Equal(1000m, r[0].PrecioNuevo);
        Assert.Equal(103m, r[1].PrecioNuevo);
    }

    [Fact]
    public void SinPorcentajeElPrecioNoCambia()
    {
        var r = CalculoRevision.Lineas([Linea("Renta", 1000m)], null);
        Assert.Equal(1000m, r[0].PrecioNuevo);
    }

    [Fact]
    public void ElAvisoLegalEsTreintaDiasAntesYFueraDePlazoSoloPorAvisar()
    {
        var efecto = new DateTime(2027, 2, 1);
        Assert.Equal(new DateTime(2027, 1, 2), CalculoRevision.AvisarAntesDel(efecto));
        Assert.False(CalculoRevision.FueraDePlazo(EstadosRevision.PorAvisar, efecto, new DateTime(2027, 1, 2)));
        Assert.True(CalculoRevision.FueraDePlazo(EstadosRevision.PorAvisar, efecto, new DateTime(2027, 1, 3)));
        Assert.False(CalculoRevision.FueraDePlazo(EstadosRevision.Avisada, efecto, new DateTime(2027, 1, 3)));
    }

    [Theory]
    [InlineData("06JUNIO01", "2026-12-04", "2027-06-01")]
    [InlineData("12DICIEMBRE", "2026-12-04", "2027-12-01")]  // el 1 de diciembre de este año ya ha pasado
    [InlineData("12", "2026-12-01", "2026-12-01")]           // hoy mismo es día 1 de ese mes
    [InlineData("01ENERO", "2026-12-04", "2027-01-01")]
    public void ProximaRevisionDesdeLaReferenciaDelErp(string referencia, string hoy, string esperada) =>
        Assert.Equal(DateTime.Parse(esperada), CalculoRevision.ProximaRevisionDesdeReferencia(referencia, DateTime.Parse(hoy)));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("JUNIO")]
    [InlineData("13X")]
    [InlineData("00")]
    public void ReferenciaSinMesValidoNoDaRevision(string? referencia) =>
        Assert.Null(CalculoRevision.ProximaRevisionDesdeReferencia(referencia, new DateTime(2026, 12, 4)));

    [Fact]
    public void SugerenciaLocalConIvaEsIpc() =>
        Assert.Equal(IndicesRevision.Ipc, CalculoRevision.SugerirIndice([Linea("Renta local", 1000m)], facturaAnteriorAlIrav: false)!.Value.Indice);

    [Fact]
    public void SugerenciaPisoExentoDependeDeLaFechaDelContrato()
    {
        var piso = new[] { Linea("Renta piso", 800m, iva: 0m), Linea("IBI", 30m, iva: 0m, suplido: true) };
        Assert.Equal(IndicesRevision.Irav, CalculoRevision.SugerirIndice(piso, facturaAnteriorAlIrav: false)!.Value.Indice);
        Assert.Equal(IndicesRevision.Ipc, CalculoRevision.SugerirIndice(piso, facturaAnteriorAlIrav: true)!.Value.Indice);
    }

    [Fact]
    public void SinLineasDeRentaNoHaySugerencia() =>
        Assert.Null(CalculoRevision.SugerirIndice([Linea("IBI", 30m, iva: 0m, suplido: true)], false));

    [Fact]
    public void PlantillaRellenaLosMarcadoresYDejaLosDesconocidos()
    {
        var v = PlantillaAviso.Valores("Inquilina SL", "Local 1", IndicesRevision.Ipc, new DateTime(2026, 10, 1), 4.9m, 1000m, 1049m, new DateTime(2027, 2, 1), "Sociedad SL");
        var texto = PlantillaAviso.Rellenar("%CLIENTE% · %INMUEBLE% · %MESINDICE% · %PORCENTAJE% · %RENTAACTUAL% → %RENTANUEVA% · %FECHAEFECTO% · %OTRO%", v);
        Assert.Equal("Inquilina SL · Local 1 · octubre 2026 · 4,9 % · 1.000,00 € → 1.049,00 € · 01/02/2027 · %OTRO%", texto);
        Assert.DoesNotMatch("%[A-Z]+%", PlantillaAviso.Rellenar(PlantillaAviso.Predeterminada.Cuerpo, v));
        Assert.DoesNotMatch("%[A-Z]+%", PlantillaAviso.Rellenar(PlantillaAviso.Predeterminada.TextoCorto, v));
    }

    // Respuestas de DATOS_SERIE del INE con la forma real (Tempus3): FK_TipoDato 1 definitivo, 2 provisional, 3 avance.
    private const string JsonIpc = """
        {"COD":"IPC290750","Nombre":"Total Nacional. Índice general. Variación anual.","FK_Unidad":135,"FK_Escala":1,"Data":[
          {"Fecha":1756677600000,"FK_TipoDato":1,"FK_Periodo":9,"Anyo":2026,"Valor":4.6,"Secreto":false},
          {"Fecha":1759269600000,"FK_TipoDato":1,"FK_Periodo":10,"Anyo":2026,"Valor":4.9,"Secreto":false},
          {"Fecha":1761951600000,"FK_TipoDato":3,"FK_Periodo":11,"Anyo":2026,"Valor":4.1,"Secreto":false}]}
        """;

    private const string JsonIrav = """
        [{"COD":"IRAV1","Nombre":"Índice de referencia para la actualización anual de los contratos de arrendamiento de vivienda.","Data":[
          {"Fecha":1756677600000,"FK_TipoDato":2,"FK_Periodo":9,"Anyo":2026,"Valor":2.61,"Secreto":false},
          {"Fecha":1759269600000,"FK_TipoDato":2,"FK_Periodo":10,"Anyo":2026,"Valor":2.57,"Secreto":false}]}]
        """;

    [Fact]
    public void LectorIneTomaElUltimoDatoQueNoEsAvance()
    {
        var ipc = LectorIne.Ultimo(IndicesRevision.Ipc, ClienteIndicesIne.SerieIpc, JsonIpc)!;
        Assert.Equal(new DateTime(2026, 10, 1), ipc.Mes);
        Assert.Equal(4.9m, ipc.Porcentaje);
        Assert.Equal("IPC290750", ipc.Serie);
        var irav = LectorIne.Ultimo(IndicesRevision.Irav, ClienteIndicesIne.SerieIrav, JsonIrav)!;
        Assert.Equal(new DateTime(2026, 10, 1), irav.Mes);
        Assert.Equal(2.57m, irav.Porcentaje);
    }

    [Fact]
    public void LectorIneSinDatosDevuelveNull()
    {
        Assert.Null(LectorIne.Ultimo(IndicesRevision.Ipc, "IPC290750", """{"COD":"IPC290750","Data":[]}"""));
        Assert.Null(LectorIne.Ultimo(IndicesRevision.Ipc, "IPC290750", """{"COD":"IPC290750","Data":[{"FK_TipoDato":3,"FK_Periodo":11,"Anyo":2026,"Valor":4.1}]}"""));
    }

    [Fact]
    public void SeriesDelIne()
    {
        Assert.Equal("IPC290750", ClienteIndicesIne.Serie(IndicesRevision.Ipc));
        Assert.Equal("IRAV1", ClienteIndicesIne.Serie(IndicesRevision.Irav));
    }
}
